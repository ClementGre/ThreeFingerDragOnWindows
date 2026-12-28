using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using WinUICommunity;

namespace ThreeFingerDragOnWindows.utils;

public static class Dialogs{
    private static bool _isOpen;

    /// <summary>
    /// Shows a dialog, or returns None if another one is already open, as WinUI throws an exception in this case.
    /// To be called on the UI thread.
    /// </summary>
    public static async Task<ContentDialogResult> ShowIfNoneOpenAsync(this ContentDialog dialog){
        if(_isOpen) return ContentDialogResult.None;
        _isOpen = true;
        try{
            return await dialog.ShowAsyncDraggable();
        } finally{
            _isOpen = false;
        }
    }
}
