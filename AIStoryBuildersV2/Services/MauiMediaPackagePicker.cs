using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Services;

public sealed class MauiMediaPackagePicker : IMediaPackagePicker
{
    public bool IsNative => true;

    public async Task<Stream?> PickAsync(CancellationToken ct = default)
    {
        var options = new PickOptions
        {
            PickerTitle = "Import Story",
            FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>> { [DevicePlatform.WinUI] = [".stybld", MediaConstants.PackageExtension] }),
        };
        var file = await MainThread.InvokeOnMainThreadAsync(() => FilePicker.Default.PickAsync(options));
        return file is null ? null : File.OpenRead(file.FullPath);
    }
}
