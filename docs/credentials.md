# Connection profiles and credentials

Connection profiles replace the legacy `.morse` files, which kept passwords in plain XML (#19). A profile never holds a
password. Both clients (Morse and RobinSPARQL) share one workspace file.

## What is written to disk

`workspace.json` in the per-user application data folder, under `AbRdfSuite`:

The folder is the one .NET reports as the user's application data folder: `%APPDATA%` on Windows (for example
`C:\Users\you\AppData\Roaming\AbRdfSuite\workspace.json`), and `$XDG_CONFIG_HOME` or `~/.config` on Linux and macOS.

The file holds each profile's name, endpoints, default graph, Ariadne namespace, user name and a **credential key**
(for example `morse:Local Fuseki`), plus the query history. It is written in one step, so a crash cannot leave half a
file. A damaged or missing file gives the default profile.

## Where passwords live

A password is looked up by credential key in an `ICredentialStore`. Stores can be chained; the first that has the key
answers, and the first that can store takes new passwords.

| Store | Platforms | Stores? | Notes |
| --- | --- | --- | --- |
| `EnvironmentCredentialStore` | all | no | Reads `ABRDF_SECRET_` plus the key in upper case with every other character replaced by `_`. For `morse:Local Fuseki` that is `ABRDF_SECRET_MORSE_LOCAL_FUSEKI`. The documented fallback for servers, containers and CI. |
| `InMemoryCredentialStore` | all | yes | Lives until the process ends. |

Morse chains the two, so a password typed into the form is kept for the session, and a password in the environment is
used whenever one is set. Typing a password never writes it to a file.

**Not done yet:** stores backed by the operating system (macOS Keychain, Windows Credential Manager or DPAPI, Linux
Secret Service) so that a typed password survives a restart. They plug into the same interface and are tracked in #19.
Until then, set the environment variable to keep a password between runs.

## RobinSPARQL connections

RobinSPARQL connections with a user name use the same stores. Their credential key is `robinsparql:<connection name>`,
so the connection `Local Fuseki` reads `ABRDF_SECRET_ROBINSPARQL_LOCAL_FUSEKI` from the environment, or the password
typed into the form that is kept in memory for the session. The password is never written to the connections file. The
key follows a rename of the connection, and deleting the connection removes the saved password (it is the same store and
key format as Morse, only the prefix differs).

## Authentication

When a profile has a user name, requests carry HTTP Basic authentication built from it and the password. Other schemes
(bearer tokens, client certificates) are not supported yet. Basic credentials are sent in clear text over `http`, so
use `https` for any endpoint that needs them.
