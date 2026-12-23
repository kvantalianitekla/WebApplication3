namespace FileStorageApi.Models;

public class StoredFile
{
    public Guid Id { get; set; }
    public string OriginalName { get; set; } = default!;
    public string StoredName { get; set; } = default!;
    public string ContentType { get; set; } = default!;
    public long Size { get; set; }
}