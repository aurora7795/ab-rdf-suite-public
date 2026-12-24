---
type: Removed
issue: 54
---
Ariadne: the legacy XML layer is gone before the first release. `EqlXmlWriter`, `EqlParser.Parse`, `IEqlTranslator`, `AriadneXmlExecutor`, `AriadneSession.ExecuteXmlAsync` and the XML form of network search are removed; EQL runs from the syntax tree only, and `AriadneSession` takes an `IEqlCompiler` such as `EqlTranslator`. Answers are still the `Results` XML. The comparison with the XML path is replaced by golden SPARQL files (#54, [ADR 0009](docs/adr/0009-eql-direct-compilation.md)).
