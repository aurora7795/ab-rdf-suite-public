### Approving on a slow store (#232)

| Step | Expected |
| --- | --- |
| Open the Changes tab with a pending change set, pause the store (`docker pause`), press Approve | After the timeout the status says the store did not answer in time and the change set is still pending; Morse keeps running |
| Unpause the store, press Approve again | The change is applied |
