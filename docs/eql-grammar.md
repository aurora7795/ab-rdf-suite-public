# EQL grammar

EQL is the statement language of Ariadne. This page is the grammar that `AbRdfSuite.Ariadne.Eql.EqlParser` implements. It
is taken from the legacy `Parser.y` and `Lexer.lex`, and checked against the 46 golden cases in `tests/golden`. See
[ADR 0005](adr/0005-eql-parser-technology.md) for how it differs from the legacy parser.

## Lexical rules

- Whitespace and line breaks separate tokens and are otherwise ignored.
- Keywords are written all upper case or all lower case. `Create` is an identifier, not a keyword.
- `ID` is a letter followed by letters and digits. It has no underscore. A keyword wins over an identifier of the same
  length, and a longer identifier wins over a keyword (`strings` is an identifier).
- `URL` is `http://`, a letter, then letters, digits and `/ . # - _`.
- `STRING` is text in single quotes. The quotes are kept in the output.
- `INT32` is an optional minus sign and digits. `FLOAT` has a fraction or an exponent.
- Symbols: `( ) , ; . @ % = < > * + - /` and `#`.
- `DESC` is a synonym for `DESCRIBE`.

## Grammar

```ebnf
statement      = begin | end | ( ddl | dml | query-list ) ";" ;
begin          = "BEGIN" "TRANSACTION" "IN" URL [ ";" ] ;
end            = "END" "TRANSACTION" [ ";" ] ;

ddl            = "CREATE" "ENTITY_TYPE" name entity-type-body
               | "ALTER" "ENTITY_TYPE" name entity-alter { "," entity-alter }
               | "DELETE" "ENTITY_TYPE" name
               | "DESCRIBE" "ENTITY_TYPE" name
               | "DESCRIBE" "ATTRIBUTE" instance
               | "LIST" "ALL_ENTITY_TYPES"
               | "CREATE" ( "DIRECTIONAL_LINK_TYPE" | "NON_DIRECTIONAL_LINK_TYPE" ) name link-type-body
               | "ALTER" "LINK_TYPE" name link-alter { "," link-alter }
               | "DELETE" "LINK_TYPE" name
               | "DESCRIBE" "LINK_TYPE" name
               | "LIST" "ALL_LINK_TYPES" ;

entity-type-body = [ "AS" "SUBCLASSOF" instance ] "(" attr-def { "," attr-def } ")" ;
attr-def       = attribute data-type ;
entity-alter   = "RENAMETO" instance
               | "ADDATTRIBUTES" "(" attr-def { "," attr-def } ")"
               | "DROPATTRIBUTES" "(" attr-def { "," attr-def } ")"
               | "MODIFYATTRIBUTES" "(" attr-mod { "," attr-mod } ")" ;
attr-mod       = attribute "RENAMETO" attribute
               | attribute "ATTRIBUTEDATATYPECHANGE" data-type ;
data-type      = "STRING" | "DATETIME" | "INTEGER" | "DECIMAL" | "FLOAT" | "DOUBLE" | "BOOLEAN" ;

link-type-body = [ "AS" "SUBPROPERTYOF" instance ] "LINKFROM" instance "," "LINKTO" instance ;
link-alter     = "RENAMETO" instance
               | "MODIFY_DIRECTIONALITY" ( "DIRECTIONAL" | "NON_DIRECTIONAL" )
               | amendment { "," amendment } ;
amendment      = ( "ADDDOMAIN" | "DROPDOMAIN" | "ADDRANGE" | "DROPRANGE" ) instance ;

dml            = "CREATE" "ENTITY" name "(" attr-value { "," attr-value } ")" [ "QUERYAS" parameter ]
               | "UPDATE" "ENTITY" name "SET" "(" attr-value { "," attr-value } ")" [ where ]
               | "DELETE" "ENTITY" name [ where ]
               | "CREATE" "LINK" name link-ends
               | "DELETE" "LINK" name link-ends
               | "UPDATE" "LINK" name link-ends "," "NEW_LINKFROM" instance "," "NEW_LINKTO" instance
                 "," "NEW_LINKNAME" instance ;
attr-value     = attribute value ;
link-ends      = "LINKFROM" instance "," "LINKTO" instance ;

query-list     = query [ "QUERYAS" parameter ] { "," query [ "QUERYAS" parameter ] } ;
query          = "SELECT" ( "*" | select-item { "," select-item } ) "FROM" name [ where ]
               | "SELECT" "NETWORK" "IN" URL "FROM" entity-ref "," entity-ref { "," entity-ref } [ where ] ;
select-item    = ID | ID "." ID | ID "@" ID "." ID ;
entity-ref     = name [ ID ] ;
where          = "WHERE" ( "*" | filter { "," filter } ) [ link { "AND" link } ] ;
filter         = [ ID "." ] attribute
                 ( [ "NOT" ] ( "=" | ">" | "<" | "LIKE" | "SOUNDSLIKE" ) value
                 | "BETWEEN" value "AND" value
                 | { "NOT" } "IN" "(" value { "," value } ")" ) ;
link           = "LINKFROM" ( ( "DIRECTIONAL_LINK" | "NON_DIRECTIONAL_LINK" ) ID "TO" ID "=" ID
                            | "ELASTIC_LINK" ID "TO" ID "WITHIN" INT32 "HOPS" ) ;

name           = ID | URL ;
attribute      = ID | URL | "UID" ;
instance       = value | URL | "%" ID "." "UID" ;
value          = ID | INT32 | FLOAT | STRING | "%" ID "." ID ;
parameter      = [ "%" ] ID ;
```

A query may be followed by `,` and another `SELECT`. After a `WHERE` clause the comma is read as the start of the next
query when `SELECT` follows it, and as another filter otherwise.

## Examples

| Verb | Statement |
| --- | --- |
| CREATE | `CREATE ENTITY_TYPE Person (name STRING, age INTEGER);` |
| CREATE | `CREATE ENTITY Person (name 'Ada Lovelace', age 36) QUERYAS p1;` |
| CREATE | `CREATE DIRECTIONAL_LINK_TYPE worksfor LINKFROM Person, LINKTO Company;` |
| ALTER | `ALTER ENTITY_TYPE Person RENAMETO Human, ADDATTRIBUTES (email STRING);` |
| ALTER | `ALTER LINK_TYPE worksfor ADDDOMAIN Employee, DROPRANGE Company;` |
| UPDATE | `UPDATE ENTITY Person SET (age 37) WHERE name = 'Ada Lovelace';` |
| DELETE | `DELETE ENTITY Person WHERE name = 'Ada Lovelace';` |
| SELECT | `SELECT name, age FROM Person WHERE age BETWEEN 20 AND 30, name NOT LIKE 'A';` |
| SELECT | `SELECT NETWORK IN http://example.org/g FROM Person p, Company c WHERE * LINKFROM DIRECTIONAL_LINK p TO c = worksfor;` |
| DESCRIBE | `DESCRIBE LINK_TYPE worksfor;` |
| Transactions | `BEGIN TRANSACTION IN http://example.org/g;` then statements, then `END TRANSACTION;` |

## Ambiguities and legacy behaviour

- `DESCRIBE ATTRIBUTE name` always writes the namespace `http://morsedata.com` (kept, see #68).
- `NOT` before an operator is written as `NOT EQUALITY` and so on. `NOT IN` writes a separate `Not` element. The executor
  reads both.
- `SOUNDSLIKE` parses, but no store operation supports it yet.
- An elastic link spans at most 10 hops, and the elastic links of one search may plan at most 1000 queries together (the product of their hop counts); a larger search is refused before the store is asked.
- Names with an underscore do not lex, and neither do keywords used as names (`date`, `to`, `is`, `set`).
- `UPDATE ENTITY` and `UPDATE LINK` parse, but running them is follow-up work (see #87).
- `QUERYAS %name` keeps the rows of a search (or the UID of a created entity). A later statement in the same transaction that uses
  `%name.column` or `%name.UID` runs once per row; several aliases are joined row by row, a search with no rows skips the statement,
  and one statement runs at most 1,000 times (#30). `SELECT *` includes the `UID` column.
  A cell of an attribute the entity does not have is empty, and `CREATE ENTITY` leaves out an empty value of an attribute that is not a
  string, so a copy made with `%name.column` does not get an invalid empty number or date (#223).
