### Client downloads: icons, .app bundle and installers (#173)

Use the archives from a Client builds run (or a release). Unsigned builds, so expect the platform warning on first launch.

| Step | Expected |
| --- | --- |
| macOS: unzip `AbRdfSuite-Morse-<version>-osx-arm64.zip` (or `osx-x64` on Intel), drag `Morse.app` to Applications, right-click, Open, Open | Morse starts; the Dock and the app switcher show the indigo triangle icon; the demo dataset loads from the bundle |
| macOS: repeat with `RobinSPARQL.app` | RobinSPARQL starts with the teal icon |
| Linux: extract the tar.gz, run `./install.sh` | The app appears in the application menu with its icon and starts; `./install.sh --uninstall` removes the entry |
| Windows: unzip, double-click `AbRdfSuite.Morse.exe` | The file and the taskbar show the app icon; the app starts |
| Windows: run `powershell -ExecutionPolicy Bypass -File install.ps1` | A Morse entry appears in the Start menu and starts the app; `-Uninstall` removes it |
