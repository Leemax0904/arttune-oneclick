Run scripts/fetch-payloads.ps1 to download the upstream release and official installers.
manifest.json records every package's source, size and SHA256. Runtime deployment is offline.
LEQ is handled natively via C# and Resources/LEQ-Engine.ps1; LEQControlPanel.exe (~201 MiB) is optional and omitted by default (pass -IncludeLeqGui to fetch it).
