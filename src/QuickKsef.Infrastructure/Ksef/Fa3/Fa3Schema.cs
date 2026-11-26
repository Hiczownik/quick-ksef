using System.Xml;
using System.Xml.Schema;

namespace QuickKsef.Infrastructure.Ksef.Fa3;

/// <summary>
/// The official FA(3) schema of the Ministry of Finance (MIT license, see Schemas/LICENSE-MF.txt),
/// embedded in this assembly. Source: https://github.com/CIRFMF/ksef-api/tree/main/faktury/schemy/FA
/// </summary>
internal static class Fa3Schema
{
    public const string Namespace = "http://crd.gov.pl/wzor/2025/06/25/13775/";
    public const string SystemCode = "FA (3)";
    public const string SchemaVersion = "1-0E";
    public const string FormValue = "FA";

    private const string MainSchemaFile = "schemat_FA3_v1-0E.xsd";
    private const string ResourcePrefix = "QuickKsef.Infrastructure.Ksef.Fa3.Schemas.";

    // Loading and compiling the schema takes a moment, so it happens once, on first use.
    private static readonly Lazy<XmlSchemaSet> Schemas = new(Load);

    /// <summary>Validates an invoice XML against FA(3). Returns the problems found; empty when it's valid.</summary>
    public static IReadOnlyList<string> Validate(byte[] xml)
    {
        var errors = new List<string>();
        var settings = new XmlReaderSettings
        {
            ValidationType = ValidationType.Schema,
            // Without warnings, an element in an unknown namespace would be skipped silently instead of failing.
            ValidationFlags = XmlSchemaValidationFlags.ReportValidationWarnings,
            Schemas = Schemas.Value,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
        settings.ValidationEventHandler += (_, e) =>
            errors.Add($"Line {e.Exception.LineNumber}: {e.Message}");

        using var stream = new MemoryStream(xml);
        using var reader = XmlReader.Create(stream, settings);
        try
        {
            while (reader.Read())
            {
            }
        }
        catch (XmlException exception)
        {
            errors.Add($"Not well-formed XML: {exception.Message}");
        }

        return errors;
    }

    private static XmlSchemaSet Load()
    {
        var schemas = new XmlSchemaSet { XmlResolver = new EmbeddedSchemaResolver() };
        using var main = OpenResource(MainSchemaFile);
        using var reader = XmlReader.Create(main, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        schemas.Add(Namespace, reader);
        schemas.Compile();
        return schemas;
    }

    private static Stream OpenResource(string fileName) =>
        typeof(Fa3Schema).Assembly.GetManifestResourceStream(ResourcePrefix + fileName)
        ?? throw new InvalidOperationException($"Embedded schema '{fileName}' is missing.");

    /// <summary>
    /// The FA(3) schema imports its base types from http://crd.gov.pl/…. This resolver serves every
    /// imported file from the embedded copies by file name, so validation never goes to the network
    /// (and can't be redirected anywhere else).
    /// </summary>
    private sealed class EmbeddedSchemaResolver : XmlResolver
    {
        public override object GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn) =>
            OpenResource(Path.GetFileName(absoluteUri.AbsolutePath));
    }
}
