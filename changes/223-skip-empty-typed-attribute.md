---
type: Fixed
issue: 223
---
`CREATE ENTITY` leaves out an empty value of a number, date or boolean attribute, so copying a search row with `QUERYAS` no longer writes an invalid empty typed value for an attribute the original did not have (#223).
