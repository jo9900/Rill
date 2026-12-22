namespace Rill.Core;

/// <summary>What the user interface needs from the operating system besides audio.</summary>
public interface IDesktop
{
    bool StartsAtLogin { get; set; }

    /// <summary>Opens a web page or a page of the Windows settings.</summary>
    void Open(string uri);
}
