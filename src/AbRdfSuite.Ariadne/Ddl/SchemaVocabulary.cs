namespace AbRdfSuite.Ariadne.Ddl;

/// <summary>The RDF, RDFS, OWL and XSD terms used to store entity, link and attribute types.</summary>
internal static class SchemaVocabulary
{
    public const string RdfType = "http://www.w3.org/1999/02/22-rdf-syntax-ns#type";
    public const string RdfsLabel = "http://www.w3.org/2000/01/rdf-schema#label";
    public const string RdfsDomain = "http://www.w3.org/2000/01/rdf-schema#domain";
    public const string RdfsRange = "http://www.w3.org/2000/01/rdf-schema#range";
    public const string RdfsSubClassOf = "http://www.w3.org/2000/01/rdf-schema#subClassOf";
    public const string OwlClass = "http://www.w3.org/2002/07/owl#Class";
    public const string OwlThing = "http://www.w3.org/2002/07/owl#Thing";
    public const string OwlDatatypeProperty = "http://www.w3.org/2002/07/owl#DatatypeProperty";
    public const string OwlObjectProperty = "http://www.w3.org/2002/07/owl#ObjectProperty";
    public const string OwlSymmetricProperty = "http://www.w3.org/2002/07/owl#SymmetricProperty";
    public const string XsdNamespace = "http://www.w3.org/2001/XMLSchema#";
}
