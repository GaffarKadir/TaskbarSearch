# TaskbarSearch

A lightweight, seamless Windows desktop application that embeds a quick search bar directly inside the **Windows Taskbar** on both Windows 10 and Windows 11.

TaskbarSearch offers integrated quick search across **YouTube**, **Google**, **ChatGPT**, **Google Gemini**, **Claude**, **Perplexity AI**, **DeepSeek**, and any custom websites you add. Switch seamlessly between them directly from your taskbar without opening a browser first.

## Features
- **Native Taskbar Integration:** Embeds directly into `Shell_TrayWnd` next to the system tray so it behaves like a built-in taskbar component—never floating on the desktop or overlapping other applications.
- **Windows 10 & Windows 11 Ready:** Automatically adapts its height, pill curvature, dark/light theme, and position to match the taskbar layout, DPI scaling, resolution changes, and Explorer restarts.
- **Unified AI & Search Popup:** Click the platform selector button on the left of the bar to open a smooth animated dropdown with **YouTube**, **Google**, **ChatGPT**, **Google Gemini**, **Claude**, **Perplexity AI**, and **DeepSeek**—switch to any tool with a single click.
- **Website Management:** Click the **Manage** gear button inside the popup to add any custom website (with URL validation, duplicate prevention, and automatic favicon detection) or remove any existing website—including built-ins—with inline confirmation. Changes persist locally in `%AppData%\TaskbarSearch\websites.json`.
- **Direct Website Launch:** Press **Enter** with an empty search box (or choose *Open website directly* from the popup) to open the selected platform's homepage immediately.
- **ChatGPT Auto-Submission:** Automatically handles finding your open ChatGPT browser window and auto-sends your query.
- **Lightweight System Footprint:** Actively trims and clears background memory when unfocused to ensure practically zero impact on system resources.
- **System Tray Management:** Easy to access and toggle visibility or "Run on Startup" state from the system tray (Notification Area).

## Requirements
- Windows 10 or Windows 11 (64-bit)
- .NET Framework 4.8 (pre-installed on Windows 10 and Windows 11)

## Installation

### From Pre-compiled Installer
1. Run `Install\TaskbarSearch-Setup.exe` and follow the installation wizard.
2. Once installed, it launches automatically and places an icon in your system tray.

### Build from Source
To build from source, you will need the .NET SDK (or Visual Studio) and Inno Setup 6 (for the installer).
1. Open `Source Code\TaskbarSearch.csproj` in Visual Studio, or run:
   ```powershell
   cd "Source Code"
   .\build_installer.ps1
   ```
2. This builds `TaskbarSearch.exe` and generates `Install\TaskbarSearch-Setup.exe`.

## Usage
- The application embeds directly into the Windows Taskbar to the left of the system tray.
- **Switch platforms:** Click the **platform logo button** on the left side of the bar (or right-click anywhere on the bar) to open the unified popup menu and select any tool in one click.
- **Search or open:** Type your query and press **Enter** (or click the search icon on the right). Pressing **Enter** on an empty bar opens the selected platform's homepage directly.
- **Manage websites:** Click the **Manage** gear button at the top-right of the popup to add new websites (name + URL) or remove any existing website with confirmation.

## Managing the App
- In the bottom right corner of your Windows taskbar (System Tray), look for the TaskbarSearch icon.
- **Left-Click:** Show or hide the search bar.
- **Right-Click:** Open the context menu to toggle **"Run on Startup"** or to **Exit** the application securely.

## License
MIT License. See `LICENSE` for more information.

## Credit 
- [CRIMS-QOLs](https://github.com/CRIMS-QOLs)
- [Asif](https://github.com/whyAsif)
