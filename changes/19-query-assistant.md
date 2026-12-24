---
type: Added
issue: 19
---
Ask in English: the EQL tab of Morse has a panel where a question is turned into EQL by a model of your choice (a command such as `ollama run`, or a server with a chat-completions API), shown and syntax-checked, and run only on **Run draft**; a draft that changes data needs a second, explicit confirmation. Ariadne gains `EqlPrompt` (schema, grammar and examples as a prompt, shared with the MCP server), `IQueryDrafter` and two drafters (#19).
