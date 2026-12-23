### Morse and RobinSPARQL: deleting a connection asks first (#164)

| Step | Expected |
| --- | --- |
| Save a second connection with a password, press Delete | A dialog names the connection and says its saved password goes too |
| Press Cancel, or Escape or Enter | The connection and password are kept |
| Press Delete again, then Delete | The connection is gone |
| With one connection left, press Delete | No dialog; the connection stays |
