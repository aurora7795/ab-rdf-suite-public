### Ask in English: draft EQL from a question (#19)

| Step | Expected |
| --- | --- |
| Open Settings and set the assistant command to `ollama run <a model you have>` (or a server and model) and save; connect to `samples/demo.nq` with namespace `http://example.org/demo#` and open the EQL tab | The **Ask in English** panel is there |
| Type *Which people are older than 40?* and press **Draft EQL** | The status says the model is being asked, then a draft appears; nothing has run and the Results tab is empty |
| Press **Run draft** | The people are listed; the Generated SPARQL tab shows what was sent |
| Ask *Remove everyone called Alan Reed* | The draft is shown with a tick box saying it would change data; **Run draft** stays off until it is ticked, and editing the text clears the tick |
| Clear the model settings and press **Draft EQL** | The status says no model is set up |
| Point the server setting at a port nothing listens on | The status says the server could not be reached; the editor and results are untouched |
