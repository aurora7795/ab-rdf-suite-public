# EQL syntax highlighting for VS Code

A TextMate grammar for the Ariadne Entity Query Language (EQL), for files ending in `.eql`. It highlights keywords
(all upper or all lower case, as the lexer requires), data types, quoted strings, `http://` IRIs and numbers.
The keyword list is generated from `src/AbRdfSuite.Ariadne/Eql/EqlLexer.cs`. See
[docs/eql-grammar.md](../../docs/eql-grammar.md) for the language.

## Try it

Copy or link this folder into your VS Code extensions folder and restart VS Code:

```powershell
# Windows
Copy-Item -Recurse editors/vscode-eql "$env:USERPROFILE\.vscode\extensions\ab-rdf-suite.vscode-eql-0.1.0"
```

```sh
# Linux and macOS
cp -r editors/vscode-eql ~/.vscode/extensions/ab-rdf-suite.vscode-eql-0.1.0
```

Then open [samples/golden.eql](samples/golden.eql), which holds every valid statement of the golden test set.

To package it, run `npm ci && npm test && npm run package` in this folder; CI does the same and uploads the `.vsix`.
Install the file with `code --install-extension vscode-eql-0.1.0.vsix`.

## Licence

[MIT](LICENSE), the same as the rest of AB RDF Suite.

## Limits

It is a grammar only: no completion, diagnostics or formatting. EQL has no comment syntax, so none is highlighted.
A language server that reuses `EqlParser` for error squiggles would be a later step.
