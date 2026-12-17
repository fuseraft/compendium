using Compendium.Ingest;

namespace Compendium.Web.Services;

public class IngestionService
{
    private readonly string _tempUploadDir;

    public IngestionService()
    {
        _tempUploadDir = Path.Combine(Path.GetTempPath(), "compendium-uploads");
        Directory.CreateDirectory(_tempUploadDir);
    }

    // Each upload gets a directory of its own, so the file keeps its name for references/ and its title.
    public async Task<string> SaveUploadedFileAsync(Stream fileStream, string fileName)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_tempUploadDir, Guid.NewGuid().ToString())).FullName;
        var name = Path.GetFileName(fileName);
        var filePath = Path.Combine(dir, string.IsNullOrWhiteSpace(name) ? "upload" : name);
        await using var fileOutput = File.Create(filePath);
        await fileStream.CopyToAsync(fileOutput);
        return filePath;
    }

    public IngestionResult IngestFiles(IEnumerable<string> filePaths, string bundleRoot, string conceptType) =>
        new IngestionPipeline().Ingest(filePaths.ToList(), bundleRoot, conceptType);

    public IngestionResult IngestDirectory(string directoryPath, string bundleRoot, string conceptType)
    {
        var pipeline = new IngestionPipeline();
        return pipeline.Ingest(directoryPath, bundleRoot, conceptType);
    }

    public void CleanupTempFile(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
                File.Delete(filePath);

            var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (dir is not null
                && Path.GetDirectoryName(dir) == Path.GetFullPath(_tempUploadDir)
                && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
        catch
        {
            // Best effort cleanup
        }
    }

    public IEnumerable<string> GetSupportedExtensions()
    {
        return new[]
        {
            ".txt", ".md", ".json", ".xml", ".csv",
            ".pdf", ".docx", ".xlsx",
            ".eml", ".msg", ".ost",
            ".drawio", ".vsdx", ".archimate"
        };
    }
}
