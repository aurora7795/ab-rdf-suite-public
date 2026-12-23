### Saved passwords survive a restart on each system (#33)

| Step | Expected |
| --- | --- |
| Windows: connect in Morse to an endpoint that needs a user name, typing the password in the form. Close and reopen Morse. | The connection works without asking for the password again. `%APPDATA%\AbRdfSuite\credentials.dat` exists and does not contain the password in readable form. |
| macOS: repeat. Then open Keychain Access and search for `AbRdfSuite`. | The connection works after the restart; an `AbRdfSuite` entry for the connection key exists. |
| Linux with GNOME Keyring or KWallet and `libsecret-tools`: repeat, then run `secret-tool lookup service AbRdfSuite account "morse:<connection name>"`. | The connection works after the restart and the command prints the password. |
| Linux without `secret-tool`: repeat. | The password is asked for again after a restart; nothing is written to disk. |
| Delete the connection in RobinSPARQL. | The saved password entry is gone from the system store. |
