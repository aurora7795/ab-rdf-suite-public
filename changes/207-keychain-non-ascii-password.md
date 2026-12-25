---
type: Fixed
issue: 207
---
macOS Keychain: a saved password that contains a character outside plain ASCII, such as an accented letter, is no longer refused with "the macOS Keychain did not accept the password" (#207). The `security` tool prints such a password as hexadecimal text, so these passwords are stored with a `utf8hex:` marker and decoded when read; plain ASCII passwords, including those saved by earlier versions, are stored and read as before.
