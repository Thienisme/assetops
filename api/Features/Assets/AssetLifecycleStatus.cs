using System.Text.Json.Serialization;

namespace AssetOps.Api.Features.Assets;

[JsonConverter(typeof(JsonStringEnumConverter<AssetLifecycleStatus>))]
public enum AssetLifecycleStatus
{
    Active,
    Disposed,
}
