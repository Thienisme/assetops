namespace AssetOps.Api.Features;

public record PageQuery(int? Page, int? PageSize)
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    // Chặn trên để (trang - 1) * số dòng không tràn số int.
    private const int MaxPage = 1_000_000;

    public int Take => PageSize ?? DefaultPageSize;

    public int Skip => ((Page ?? 1) - 1) * Take;

    public Dictionary<string, string> Validate()
    {
        var errors = new Dictionary<string, string>();
        if (Page is < 1 or > MaxPage)
        {
            errors["page"] = $"Số trang phải từ 1 đến {MaxPage}.";
        }

        if (PageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = $"Mỗi trang có từ 1 đến {MaxPageSize} dòng.";
        }

        return errors;
    }
}
