### Store timeouts are reported as timeouts (#218)

| Step | Expected |
| --- | --- |
| In the connection dialog, enter a query endpoint on an address that drops packets (for example a firewalled port) and press Test | After the HTTP timeout the message says the endpoint did not answer in time, not "Cancelled." |
| Run a SPARQL query against a store that has been paused (`docker pause`) | The result says the store did not answer in time |
| Start a long query and press Cancel | The result still says "Cancelled." |
