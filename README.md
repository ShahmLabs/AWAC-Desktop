# AWAC-Desktop

Windows desktop control center for AWAC workload status, telemetry and operating modes.

The WPF client uses a [Python bridge](src/Client/bridge.py) to communicate with the local [AWAC controller](https://github.com/ShahmLabs/AWAC-Controller). Live controls require a configured controller installation.

Build on Windows with the .NET 8 SDK.

```powershell
dotnet build src/AWAC.csproj -c Release
```

The [release ZIP](https://github.com/ShahmLabs/AWAC-Desktop/releases/latest) includes the client and bridge scripts.
