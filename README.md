# AWAC-Desktop

Windows dashboard for model selection, GPU usage, inference and training. HLV manages host resources.

The WPF client uses a [Python bridge](src/Client/bridge.py) to communicate with the local [AWAC controller](https://github.com/ShahmLabs/AWAC-Controller). Live controls require a configured controller installation.

Build on x64 Windows with the .NET 8 SDK and the Windows .NET Framework compiler. Include `AWAC.ModelBridge.exe` alongside `AWAC.exe` and the Client directory. The bridge runs the installed Python 3.13 runtime in isolated mode under its own process name.

```powershell
dotnet build src/AWAC.csproj -c Release
```

The [release ZIP](https://github.com/ShahmLabs/AWAC-Desktop/releases/latest) includes the client and bridge scripts.

## Where to make changes

- [Dashboard.cs](src/AwacNative/Dashboard.cs) renders the WPF controls. [ModePresentation.cs](src/AwacNative/ModePresentation.cs) maps controller state to the displayed mode.
- [win_pipe.py](src/Client/win_pipe.py) handles the Windows pipe connection. The controller must be running for integration checks.
- [ModelBridge.cs](src/ModelBridge.cs) hosts the local bridge. The historical host policy script is excluded from desktop deployment.

The project targets x64 Windows. A successful build checks the client and its packaged resources. It does not exercise the live controller.
