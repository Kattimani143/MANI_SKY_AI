using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ManiSkyAI.Models;

public sealed class ChatItemViewModel : INotifyPropertyChanged
{
    private string _content = string.Empty;
    private string _status = string.Empty;

    public string Role { get; set; } = "user"; // "user" | "assistant" | "system"
    public bool IsUser => Role == "user";
    public bool IsSystem => Role == "system";
    public string SenderLabel => Role switch
    {
        "user" => "YOU",
        "assistant" => "MANI SKY AI",
        _ => "SYSTEM"
    };
    public string TimeLabel { get; set; } = DateTime.Now.ToString("HH:mm");

    public string Content
    {
        get => _content;
        set { if (_content != value) { _content = value; OnPropertyChanged(); } }
    }

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
