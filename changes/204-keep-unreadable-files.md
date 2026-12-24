---
type: Fixed
issue: 204
---
An unreadable `workspace.json` or Windows `credentials.dat` is copied to `<name>.unreadable` before the next save can overwrite it, so a damaged file no longer loses every saved connection or secret (#204).
