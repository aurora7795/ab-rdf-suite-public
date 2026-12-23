---
type: Fixed
issue: 188
---
EQL: `DESCRIBE ATTRIBUTE name` now looks the attribute up in the session namespace instead of the fixed legacy namespace `http://morsedata.com/`, so attributes created with a bare name can be described (#188).
