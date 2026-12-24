### macOS Keychain: password stored through standard input (#207)

| Step | Expected |
| --- | --- |
| On a Mac, save a connection with the password `p"w\1 é` in Morse, then restart Morse | The connection still works without asking for the password again |
| While saving, run `ps -ww -A \| grep add-generic` in a terminal | No process shows the password in its arguments |
| Open Keychain Access and find the item named `AbRdfSuite` | The item exists with the saved account name |
