namespace AssetOps.Api.Features;

public static class TextInput
{
    // Bỏ khoảng trắng thừa, chuỗi rỗng thành null. PostgreSQL không lưu được ký tự NUL.
    // Một chữ có dấu có thể gõ bằng nhiều cách mã hóa khác nhau, nên đưa về cùng một dạng.
    public static string? Clean(string? value)
    {
        var text = value?.Replace("\0", "").Trim().Normalize();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
