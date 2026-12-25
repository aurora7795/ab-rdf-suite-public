---
type: Fixed
issue: 265
---
Linux: a password saved to the Secret Service (GNOME Keyring, KWallet) is read back after saving and stored again if the keyring kept it empty, which happened for the first secret of a fresh keyring session; if it still does not stay, saving reports the failure (#265).
