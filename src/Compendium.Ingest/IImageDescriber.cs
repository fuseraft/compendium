namespace Compendium.Ingest;

/// <summary>Writes a text description of an image, so an ingested image has content to search and read.</summary>
public interface IImageDescriber
{
    /// <summary>Who wrote the description, recorded on the concept (for example <c>model:gpt-5</c>).</summary>
    string Name { get; }

    /// <summary>Largest image, in bytes, the describer accepts.</summary>
    long MaxBytes { get; }

    string Describe(byte[] image, string mediaType, string fileName);
}
