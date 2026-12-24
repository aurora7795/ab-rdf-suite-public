---
type: Fixed
issue: 221
---
A network search refuses an elastic link of more than 10 hops (or elastic links that would plan more than 1000 queries) with a clear error, and a hop count that is not a number is an Ariadne error instead of a crash (#221).
