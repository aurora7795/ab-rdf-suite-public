### Changes tab: review what an AI client proposed (#46)

| Step | Expected |
| --- | --- |
| Start `abrdf-mcp` with `--changes <folder>` against a store, set the same folder in Morse under Settings, and ask the agent to propose adding a person, changing an age and deleting another | Nothing changes in the store |
| Connect Morse to the same store, open **New tab → Changes** | The proposal is listed; the Graph tab shows the new entity (+), the changed one (~) and the removed one (−) with its links dashed, and the Values tab lists old and new values |
| Press **Approve and apply** | The store has all three changes; the proposal leaves the list; the activity log shows who applied it |
| Propose another, type a reason and press **Reject** | The store is unchanged; tick *Show decided too* to see it with the reason under Decision |
| Propose a change, then change the same data in the canvas before approving | The diff shows the current values; if the store refuses the update, the status says so and nothing is applied |
