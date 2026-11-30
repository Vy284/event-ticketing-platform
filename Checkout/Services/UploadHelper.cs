namespace Checkout.Services;

public static class UploadHelper
{
    private static readonly string[] Allowed = { ".jpg", ".jpeg", ".png", ".webp" };
    public const long MaxBytes = 5 * 1024 * 1024;

    public static (bool Ok, string? Error) Validate(IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!Allowed.Contains(ext)) return (false, "Chỉ chấp nhận ảnh .jpg, .jpeg, .png, .webp.");
        if (file.Length > MaxBytes) return (false, "Ảnh tối đa 5MB.");
        return (true, null);
    }

    // Tên file do server tự tạo, không dùng tên người dùng gửi
    public static async Task<string> SaveAsync(IFormFile file, string webRoot, string subFolder)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var dir = Path.Combine(webRoot, "uploads", subFolder);
        Directory.CreateDirectory(dir);
        var name = Guid.NewGuid().ToString("N") + ext;
        await using var fs = File.Create(Path.Combine(dir, name));
        await file.CopyToAsync(fs);
        return $"/uploads/{subFolder}/{name}";
    }
}