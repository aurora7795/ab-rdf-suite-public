### Morse: EQL highlighting stays readable after switching theme (#199)

| Step | Expected |
| --- | --- |
| Open Morse in the dark theme, go to the EQL tab and type `SELECT name FROM Person WHERE age > 40;` | Keywords are light blue on the dark editor |
| Open Settings and switch to the light theme with the EQL tab open | Keywords (`SELECT`, `FROM`, `WHERE`) turn dark blue and are easy to read on the pale background |
| Switch back to dark, then to light again | The colours follow the theme each time |
