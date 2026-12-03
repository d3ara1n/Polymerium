using System.Linq;
using Avalonia;
using Avalonia.Input;

namespace Polymerium.Avalonia.Utilities;

public static class TextEditingHelper
{
    public static KeyGesture? SelectAllGesture =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.SelectAll.FirstOrDefault();
}
