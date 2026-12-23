---
type: Added
issue: 33
---
Passwords typed into Morse or RobinSPARQL are now kept by the operating system (macOS Keychain, Linux Secret Service through `secret-tool`, Windows DPAPI) and survive a restart; the environment variable still wins and memory is the fallback (#33).
