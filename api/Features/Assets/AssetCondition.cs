using System.Text.Json.Serialization;

namespace AssetOps.Api.Features.Assets;

[JsonConverter(typeof(JsonStringEnumConverter<AssetCondition>))]
public enum AssetCondition
{
    Operational,
    OutOfService,
}
