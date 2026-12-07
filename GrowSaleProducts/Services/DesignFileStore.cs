namespace GrowSaleProducts.Services;

// Files customers give us live outside wwwroot under a random name, so a file can only
// be reached through a controller action that has checked who is asking.
public class DesignFileStore(IWebHostEnvironment environment)
{
    public const string Analyses = "analyses";
    public const string Previews = "studio-previews";
    public const string PrintFiles = "studio-print";
    public const string Assets = "studio-assets";
    public const string EnquiryDesigns = "designs";

    public async Task<string> SaveAsync(string folder, Stream content, string extension)
    {
        var directory = Directory.CreateDirectory(Path.Combine(environment.ContentRootPath, "uploads", folder)).FullName;
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await using var output = File.Create(Path.Combine(directory, fileName));
        await content.CopyToAsync(output);
        return fileName;
    }

    public async Task<string> SaveAsync(string folder, IFormFile file, string extension)
    {
        await using var stream = file.OpenReadStream();
        return await SaveAsync(folder, stream, extension);
    }

    // GetFileName strips any folder a stored value might contain, so this cannot leave the uploads folder.
    public string? PathOf(string folder, string? fileName)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName)) return null;
        var path = Path.Combine(environment.ContentRootPath, "uploads", folder, safeName);
        return File.Exists(path) ? path : null;
    }

    public async Task<string?> CopyAsync(string fromFolder, string? fileName, string toFolder)
    {
        var source = PathOf(fromFolder, fileName);
        if (source is null) return null;
        await using var stream = File.OpenRead(source);
        return await SaveAsync(toFolder, stream, Path.GetExtension(source).ToLowerInvariant());
    }

    public void Delete(string folder, string? fileName)
    {
        var path = PathOf(folder, fileName);
        if (path is null) return;
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // The database row is already gone; a locked file should not fail the request.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above: cleanup can be retried by the host if needed.
        }
    }
}
