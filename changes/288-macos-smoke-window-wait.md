---
type: Fixed
issue: 288
---
CI: the client smoke test waits up to a minute for the app window and tells an app that exited apart from one that never showed a window, so slow macOS runners no longer fail it at random (#288).
