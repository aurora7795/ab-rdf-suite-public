---
type: Fixed
issue: 252
---
`CREATE DIRECTIONAL_LINK_TYPE` and `CREATE NON_DIRECTIONAL_LINK_TYPE` stored the direction the wrong way round: a directional link type was saved as symmetric (holding in both directions) and a non-directional one as one-way, the opposite of the Types tab and ALTER ... MODIFY_DIRECTIONALITY. New link types now match them (#252). Link types already created through EQL before this change may be stored the wrong way round and are not changed. To check one, open it in the Types tab (or run `DESCRIBE LINK_TYPE name;`) and compare its directionality with what you meant; to correct it, run `ALTER LINK_TYPE name MODIFY_DIRECTIONALITY DIRECTIONAL;` or `NON_DIRECTIONAL;`.
