using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Serilog;
namespace ArtTuneOneClick.Core.Audio;
public sealed class WasapiRelayEngine : IDisposable, IMMNotificationClient
{
    private static readonly HashSet<Guid> WatchedPropertyFormats =
    [
        new("a45c254e-df1c-4efd-8020-67d146a850e0"), // PKEY_Device_FriendlyName / DeviceDesc
        new("b3f8fa53-0004-438e-9003-51a46e139bfc"), // PKEY_DeviceInterface_FriendlyName
        new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), // PKEY_AudioEndpoint_FormFactor
        new("f19f064d-082c-4e27-bc73-6882a1bb8e4c"), // PKEY_AudioEngine_DeviceFormat
    ];
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly object reconnectGate = new();
    private readonly MMDeviceEnumerator monitor = new();
    private WasapiCapture? capture;
    private WasapiOut? output;
    private MMDevice? inputDevice, outputDevice;
    private BufferedWaveProvider? buffer;
    private EventHandler<StoppedEventArgs>? onRecordingStopped;
    private EventHandler<StoppedEventArgs>? onPlaybackStopped;
    private string? inputId, outputId;
    private CancellationTokenSource? reconnect;
    private bool requested, disposed;
    public bool IsRunning { get; private set; }
    public bool Muted { get; set; }
    public float ListeningGain { get; set; } = 1;
    public float Peak { get; private set; }
    public event Action? DevicesChanged;
    public string? Error { get; private set; }
    public double BufferMilliseconds => buffer?.BufferedDuration.TotalMilliseconds ?? 0;
    public int RequestedLatencyMs => 10;
    public WasapiRelayEngine() => monitor.RegisterEndpointNotificationCallback(this);
    public void ValidateOutput(string physicalId)
    {
        using var device = monitor.GetDevice(physicalId);
        if (device.DataFlow != DataFlow.Render || device.State != DeviceState.Active) throw new InvalidOperationException("所选输出设备未连接，请重新选择耳机或 DAC。");
        using var client = device.AudioClient;
        var mix = client.MixFormat;
        StereoOutputAdapter.Validate(mix.Channels, mix.SampleRate);
        // Format validation only: never start a stream during preflight.
        var silent = new SignalGenerator(mix.SampleRate, 2) { Gain = 0 };
        _ = new SharedOutputWaveProvider(new StereoOutputAdapter(silent, mix.Channels), mix);
    }
    public async Task Start(string sourceId, string physicalId)
    {
        if (sourceId == physicalId) throw new ArgumentException("输入与输出设备不能相同。");
        await gate.WaitAsync();
        try
        {
            if (disposed) throw new ObjectDisposedException(nameof(WasapiRelayEngine));
            CancelReconnect();
            requested = false;
            StopCore();
            requested = true; inputId = sourceId; outputId = physicalId; Error = null;
            inputDevice = monitor.GetDevice(sourceId); outputDevice = monitor.GetDevice(physicalId);
            if (inputDevice.DataFlow != DataFlow.Capture || outputDevice.DataFlow != DataFlow.Render) throw new InvalidOperationException("音频中继设备方向错误。");
            capture = new WasapiCapture(inputDevice, true, 10);
            if (capture.WaveFormat.Channels != 2) throw new InvalidOperationException("请将 Unified Output 配置为双声道。");
            buffer = new BufferedWaveProvider(capture.WaveFormat) { BufferDuration = TimeSpan.FromMilliseconds(100), DiscardOnBufferOverflow = true, ReadFully = true };
            ISampleProvider samples = buffer.ToSampleProvider();
            using var outputClient = outputDevice.AudioClient;
            var mix = outputClient.MixFormat;
            if (samples.WaveFormat.SampleRate != mix.SampleRate) samples = new WdlResamplingSampleProvider(samples, mix.SampleRate);
            samples = new StereoOutputAdapter(samples, mix.Channels);
            var volume = new ListeningVolumeProvider(samples, () => Muted ? 0 : ListeningGain);
            var meter = new MeteringSampleProvider(volume);
            meter.StreamVolume += (_, e) => Peak = e.MaxSampleValues.Max();
            output = new WasapiOut(outputDevice, AudioClientShareMode.Shared, true, RequestedLatencyMs);
            output.Init(new SharedOutputWaveProvider(meter, mix));
            onRecordingStopped = (_, e) => OnFault(e.Exception);
            onPlaybackStopped = (_, e) => { if (e.Exception != null) OnFault(e.Exception); };
            capture.DataAvailable += OnData;
            capture.RecordingStopped += onRecordingStopped;
            output.PlaybackStopped += onPlaybackStopped;
            // Start capture first to avoid the initial empty-buffer burst.
            capture.StartRecording(); await Task.Delay(20);
            output.Play(); IsRunning = true;
        }
        catch (Exception e) { Error = e.Message; StopCore(); throw; }
        finally { gate.Release(); }
    }
    private void OnData(object? sender, WaveInEventArgs e)
    {
        var current = buffer;
        if (current == null) return;
        if (current.BufferedDuration.TotalMilliseconds > 70) current.ClearBuffer();
        current.AddSamples(e.Buffer, 0, e.BytesRecorded);
    }
    private void OnFault(Exception? exception)
    {
        if (exception == null || !requested || disposed) return;
        Error = exception.Message; IsRunning = false; Log.Warning(exception, "Relay device stopped"); ScheduleReconnect();
    }
    private void CancelReconnect()
    {
        CancellationTokenSource? previous;
        lock (reconnectGate) { previous = reconnect; reconnect = null; }
        if (previous == null) return;
        try { previous.Cancel(); }
        finally { previous.Dispose(); }
    }
    private void ScheduleReconnect()
    {
        if (!requested || disposed) return;
        CancellationToken token;
        CancellationTokenSource? previous;
        lock (reconnectGate)
        {
            if (!requested || disposed) return;
            previous = reconnect;
            reconnect = new CancellationTokenSource();
            token = reconnect.Token;
        }
        if (previous != null) { try { previous.Cancel(); } finally { previous.Dispose(); } }
        _ = Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 8 && !token.IsCancellationRequested; attempt++)
            {
                try { await Task.Delay(Math.Min(1000 * (attempt + 1), 5000), token); if (requested && !disposed && inputId != null && outputId != null) { await Start(inputId, outputId); return; } }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { Error = ex.Message; Log.Warning(ex, "Relay reconnect {Attempt}", attempt); }
            }
        }, token);
    }
    public async Task Stop()
    {
        requested = false; CancelReconnect();
        await gate.WaitAsync(); try { StopCore(); } finally { gate.Release(); }
    }
    private void StopCore()
    {
        IsRunning = false; Peak = 0;
        if (capture != null)
        {
            capture.DataAvailable -= OnData;
            if (onRecordingStopped != null) capture.RecordingStopped -= onRecordingStopped;
            capture.StopRecording(); capture.Dispose(); capture = null; onRecordingStopped = null;
        }
        if (output != null)
        {
            if (onPlaybackStopped != null) output.PlaybackStopped -= onPlaybackStopped;
            output.Stop(); output.Dispose(); output = null; onPlaybackStopped = null;
        }
        inputDevice?.Dispose(); inputDevice = null; outputDevice?.Dispose(); outputDevice = null; buffer = null;
    }
    public void Dispose()
    {
        disposed = true; requested = false; CancelReconnect();
        monitor.UnregisterEndpointNotificationCallback(this);
        StopCore(); monitor.Dispose(); gate.Dispose();
    }
    public void OnDeviceStateChanged(string id, DeviceState state) { DevicesChanged?.Invoke(); if (id == inputId || id == outputId) { if (state != DeviceState.Active) IsRunning = false; ScheduleReconnect(); } }
    public void OnDeviceAdded(string id) { DevicesChanged?.Invoke(); if (id == inputId || id == outputId) ScheduleReconnect(); }
    public void OnDeviceRemoved(string id) { DevicesChanged?.Invoke(); if (id == inputId || id == outputId) { IsRunning = false; ScheduleReconnect(); } }
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string id) { if (flow != DataFlow.Capture) DevicesChanged?.Invoke(); }
    public void OnPropertyValueChanged(string id, PropertyKey key) { if (WatchedPropertyFormats.Contains(key.formatId)) DevicesChanged?.Invoke(); }
}
