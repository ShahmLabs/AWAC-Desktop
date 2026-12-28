# AWAC-Desktop

Windows desktop control center for AWAC workload status, telemetry and operating modes.

The WPF client uses a [Python bridge](src/Client/bridge.py) to communicate with the local [AWAC controller](https://github.com/ShahmLabs/AWAC-Controller). Live controls require a configured controller installation.

Build on Windows with the .NET 8 SDK.

```powershell
dotnet build src/AWAC.csproj -c Release
```

The [release ZIP](https://github.com/ShahmLabs/AWAC-Desktop/releases/latest) includes the client and bridge scripts.

## Where to make changes

- [Dashboard.cs](src/AwacNative/Dashboard.cs) renders the WPF controls. [ModePresentation.cs](src/AwacNative/ModePresentation.cs) maps controller state to the displayed mode.
- [win_pipe.py](src/Client/win_pipe.py) handles the Windows pipe connection. The controller must be running for integration checks.
- [The deployment copy](deployed/AWAC/Desktop) records the installed policy script. Edit [the source copy](src/Policy/Set-ControllerPolicy.ps1) for future builds.

The project targets x64 Windows. A successful build checks the client and its packaged resources. It does not exercise the live controller.
