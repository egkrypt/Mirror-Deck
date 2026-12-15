# Architecture

```mermaid
flowchart TD
    Shell["Avalonia desktop and tray"] --> Sessions["Core SessionManager"]
    Shell --> Theme["CustomizeStore and theme tokens"]
    Shell --> Diag["Connection diagnostics"]
    Shell --> Android["ScrcpyCastEngine"]
    Android --> Tools["External adb and scrcpy"]
    Tools --> Cast["Android or VR viewer / streaming window"]
    Shell --> Receiver["DesktopReceiver on a Windows STA"]
    Receiver --> Sessions
    Receiver --> Windows["WPF player and approval dialogs"]
    Receiver --> Engine["EngineHost"]
    Engine --> Native["Native receiver and decoder"]
    Native --> Recorder["Media Foundation recorder"]
    Native --> Feed["Clean feed"]
    Native --> AirPlay["UxPlay and DNS-SD"]
    Receiver --> Miracast["Windows Miracast"]
    Theme --> Windows
```

The Avalonia shell passes commands to the Windows dispatcher. In the embedded AirPlay path, EngineHost runs EngineDaemon in the desktop process and communicates over the engine pipe. A fatal native crash can end the desktop. The standalone worker recovery test covers a separate process path.

The session manager tracks runs independently. Android and VR use external processes. On Windows, app-owned helper processes use a job object. AirPlay and Miracast share a native player slot. The grid arranges controls and supports separate viewer windows.
