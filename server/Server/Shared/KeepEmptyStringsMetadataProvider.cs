using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace Server.Shared;

/// <summary>
/// Keeps an empty query parameter an empty string. By default, MVC turns it into null,
/// even for a non-nullable parameter.
/// </summary>
public sealed class KeepEmptyStringsMetadataProvider : IDisplayMetadataProvider
{
    public void CreateDisplayMetadata(DisplayMetadataProviderContext context)
    {
        context.DisplayMetadata.ConvertEmptyStringToNull = false;
    }
}
