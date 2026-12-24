---
type: Fixed
issue: 207
---
The macOS Keychain store no longer passes the password as a command-line argument; it goes in through standard input, and the stored value is read back to confirm it (#207). Credential tools that print a lot, or never exit, no longer hang the caller: output is drained while input is written, and a tool is killed after 30 seconds (#208).
