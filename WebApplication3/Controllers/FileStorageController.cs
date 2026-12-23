using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using FileStorageApi.Models;

namespace FileStorageApi.Controllers;

[ApiController]
[Route("api/{storage}")]
public class FileStorageController : ControllerBase
{
    private readonly IMemoryCache _cache;
    private readonly string folder = "Files";

    private static readonly string[] Allowed =
    {
        ".pdf", ".png", ".jpg", ".txt"
    };

    private const long MaxSize = 10 * 1024 * 1024;

    private static List<StoredFile> diskFiles = new();

    public FileStorageController(IMemoryCache cache)
    {
        _cache = cache;
        Directory.CreateDirectory(folder);
    }

    [HttpPost("upload")]
    public async Task<IActionResult> Upload(string storage, IFormFile file)
    {
        if (storage != "disk" && storage != "cache")
            return BadRequest();

        if (file == null || file.Length == 0)
            return BadRequest("No file uploaded.");

        if (file.Length > MaxSize)
            return StatusCode(413, "File is too large.");

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();

        if (!Allowed.Contains(ext))
            return StatusCode(415, "File type is not allowed.");

        var id = Guid.NewGuid();

        var name = $"{id}{ext}";

        using var memoryStream = new MemoryStream();

        await file.CopyToAsync(memoryStream);

        var fileData = new CachedFile
        {
            FileName = Path.GetFileName(file.FileName),
            ContentType = file.ContentType,
            Content = memoryStream.ToArray()
        };

        var storedFile = new StoredFile
        {
            Id = id,
            OriginalName = Path.GetFileName(file.FileName),
            StoredName = name,
            ContentType = file.ContentType,
            Size = file.Length
        };

        if (storage == "disk")
        {
            var path = Path.Combine(folder, name);

            await System.IO.File.WriteAllBytesAsync(path, fileData.Content);

            diskFiles.Add(storedFile);
        }
        else
        {
            _cache.Set(id.ToString(), fileData, TimeSpan.FromMinutes(5));

            _cache.Set(id + "_info", storedFile, TimeSpan.FromMinutes(5));

            var ids = _cache.Get<List<Guid>>("cacheIds") ?? new List<Guid>();

            ids.Add(id);

            _cache.Set("cacheIds", ids, TimeSpan.FromMinutes(5));
        }

        return Ok(new
        {
            id,
            originalName = storedFile.OriginalName,
            size = storedFile.Size,
            downloadUrl = $"/api/{storage}/download/{id}"
        });
    }

    [HttpGet("download/{id}")]
    public IActionResult Download(string storage, Guid id)
    {
        if (storage == "disk")
        {
            var file = diskFiles.FirstOrDefault(x => x.Id == id);

            if (file == null)
                return NotFound();

            var path = Path.Combine(folder, file.StoredName);

            if (!System.IO.File.Exists(path))
                return NotFound();

            var bytes = System.IO.File.ReadAllBytes(path);

            return File(bytes, file.ContentType, file.OriginalName);
        }

        if (storage == "cache")
        {
            if (!_cache.TryGetValue(id.ToString(), out CachedFile? file))
                return NotFound();

            return File(file.Content, file.ContentType, file.FileName);
        }

        return BadRequest();
    }

    [HttpGet("files")]
    public IActionResult GetFiles(string storage)
    {
        if (storage == "disk")
            return Ok(diskFiles);

        if (storage == "cache")
        {
            var files = new List<StoredFile>();

            var ids = _cache.Get<List<Guid>>("cacheIds") ?? new List<Guid>();

            foreach (var id in ids)
            {
                if (_cache.TryGetValue(id + "_info", out StoredFile? file))
                    files.Add(file);
            }

            return Ok(files);
        }

        return BadRequest();
    }

    [HttpDelete("files/{id}")]
    public IActionResult Delete(string storage, Guid id)
    {
        if (storage == "disk")
        {
            var file = diskFiles.FirstOrDefault(x => x.Id == id);

            if (file == null)
                return NotFound();

            var path = Path.Combine(folder, file.StoredName);

            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);

            diskFiles.Remove(file);

            return NoContent();
        }

        if (storage == "cache")
        {
            if (!_cache.TryGetValue(id + "_info", out StoredFile? file))
                return NotFound();

            _cache.Remove(id.ToString());
            _cache.Remove(id + "_info");

            return NoContent();
        }

        return BadRequest();
    }
}