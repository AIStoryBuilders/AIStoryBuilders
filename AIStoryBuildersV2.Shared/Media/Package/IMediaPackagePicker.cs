namespace AIStoryBuildersV2.Shared.Media;

/// <summary>
/// The desktop app's own file dialog for Import Story, which opens a file of any size without copying it into memory.
/// The browser has none (null) and keeps the InputFile control.
/// </summary>
public interface IMediaPackagePicker
{
    bool IsNative { get; }

    /// <returns>A seekable stream, or null when the user cancelled.</returns>
    Task<Stream?> PickAsync(CancellationToken ct = default);
}

public sealed class NoMediaPackagePicker : IMediaPackagePicker
{
    public bool IsNative => false;
    public Task<Stream?> PickAsync(CancellationToken ct = default) => Task.FromResult<Stream?>(null);
}
