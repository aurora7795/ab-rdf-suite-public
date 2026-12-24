### Installers: setup.exe, AppImage and dmg (#180)

| Step | Expected |
| --- | --- |
| Windows: double-click `AbRdfSuite-Morse-<version>-win-x64-setup.exe`, accept the SmartScreen warning, finish the wizard | Morse is installed without an administrator prompt, a Start menu entry exists and Morse opens from the last page |
| Windows: Settings, Apps, uninstall Morse | The Start menu entry and the install folder are gone |
| Linux: `chmod +x` the `.AppImage` and double-click it | Morse opens with its icon; nothing is written outside the home folder |
| macOS: open the `.dmg`, drag Morse onto Applications, eject, right-click the app, Open | Morse opens after the Gatekeeper prompt |
