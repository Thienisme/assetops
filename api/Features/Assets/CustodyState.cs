using System.Text.Json.Serialization;

namespace AssetOps.Api.Features.Assets;

[JsonConverter(typeof(JsonStringEnumConverter<CustodyState>))]
public enum CustodyState
{
    Available,
    Assigned,
    InTransfer,
}
