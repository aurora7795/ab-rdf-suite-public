### VS Code extension: install the packaged `.vsix` (#49)

| Step | Expected |
| --- | --- |
| Download the `vscode-eql-vsix` artefact from a CI run and run `code --install-extension vscode-eql-0.1.0.vsix`. | VS Code reports the extension is installed. |
| Open a `.eql` file, for example `editors/vscode-eql/samples/golden.eql`. | The language shows as EQL; keywords, data types, strings, IRIs and numbers are coloured. |
