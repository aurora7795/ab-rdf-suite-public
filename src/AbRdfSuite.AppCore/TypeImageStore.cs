using System.Security.Cryptography;
using System.Text;

namespace AbRdfSuite.AppCore;

/// <summary>
/// Keeps the pictures that a user chose for entity types, as files in one folder on this computer. They are not part of
/// the store, so they follow the user and not the data. The file name is derived from the type IRI.
/// </summary>
public sealed class TypeImageStore
{
    private readonly string folder;

    /// <summary>Initializes a new instance of the <see cref="TypeImageStore"/> class.</summary>
    /// <param name="folder">The folder to keep the pictures in; created when the first picture is added.</param>
    public TypeImageStore(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        this.folder = folder;
    }

    /// <summary>Gets the default store under the user's application data folder.</summary>
    /// <returns>The store.</returns>
    public static TypeImageStore Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AbRdfSuite", "type-images"));

    /// <summary>Copies a picture in for an entity type, replacing the old one.</summary>
    /// <param name="typeIri">The full IRI of the entity type.</param>
    /// <param name="sourcePath">The picture file (PNG, JPEG, BMP, GIF or WebP).</param>
    /// <returns>The path of the stored copy.</returns>
    public string Set(string typeIri, string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeIri);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        Directory.CreateDirectory(folder);
        Remove(typeIri);
        var target = PathFor(typeIri, Path.GetExtension(sourcePath).ToLowerInvariant());
        File.Copy(sourcePath, target, overwrite: true);
        return target;
    }

    /// <summary>Writes a picture for an entity type from its bytes, replacing the old one.</summary>
    /// <param name="typeIri">The full IRI of the entity type.</param>
    /// <param name="extension">The file extension including the dot, for example <c>.png</c>.</param>
    /// <param name="bytes">The picture.</param>
    /// <returns>The path of the stored copy.</returns>
    public string SetBytes(string typeIri, string extension, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(typeIri);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);
        ArgumentNullException.ThrowIfNull(bytes);
        Directory.CreateDirectory(folder);
        Remove(typeIri);
        var target = PathFor(typeIri, extension.ToLowerInvariant());
        File.WriteAllBytes(target, bytes);
        return target;
    }

    /// <summary>Finds the picture of an entity type.</summary>
    /// <param name="typeIri">The full IRI of the entity type.</param>
    /// <returns>The path of the stored picture, or <see langword="null"/> when there is none.</returns>
    public string? Get(string typeIri)
    {
        if (!Directory.Exists(folder))
        {
            return null;
        }

        var stem = Stem(typeIri);
        return Directory.EnumerateFiles(folder, stem + ".*").FirstOrDefault();
    }

    /// <summary>Removes the picture of an entity type, if there is one.</summary>
    /// <param name="typeIri">The full IRI of the entity type.</param>
    public void Remove(string typeIri)
    {
        if (Get(typeIri) is { } existing)
        {
            File.Delete(existing);
        }
    }

    /// <summary>Gives a colour for a type that has no picture, the same each time, as <c>#RRGGBB</c>.</summary>
    /// <param name="typeName">The entity type name.</param>
    /// <returns>A mid-tone colour.</returns>
    public static string ColourFor(string typeName)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(typeName ?? string.Empty));
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"#{90 + (hash[0] % 110):X2}{90 + (hash[1] % 110):X2}{90 + (hash[2] % 110):X2}");
    }

    private static string Stem(string typeIri) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(typeIri)))[..16];

    private string PathFor(string typeIri, string extension) => Path.Combine(folder, Stem(typeIri) + extension);
}
