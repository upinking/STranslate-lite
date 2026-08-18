using System.Runtime.InteropServices;
using System.Windows;

namespace STranslate;

internal sealed class SelectionCaptureService
{
    internal async Task<string?> CaptureAsync(int timeoutMilliseconds = 700, CancellationToken cancellationToken = default)
    {
        IDataObject? snapshot = null;
        try
        {
            snapshot = SnapshotClipboard();
            var sequence = GetClipboardSequenceNumber();
            ReleaseModifierKeys();
            SendCopy();

            var deadline = Environment.TickCount64 + timeoutMilliseconds;
            while (Environment.TickCount64 < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (GetClipboardSequenceNumber() != sequence)
                {
                    await Task.Delay(35, cancellationToken);
                    return TryGetClipboardText()?.Trim();
                }
                await Task.Delay(10, cancellationToken);
            }
            return null;
        }
        finally
        {
            if (snapshot is not null) RestoreClipboard(snapshot);
        }
    }

    private static IDataObject? SnapshotClipboard()
    {
        try
        {
            var source = Clipboard.GetDataObject();
            if (source is null) return null;
            var snapshot = new DataObject();
            foreach (var format in source.GetFormats(false))
            {
                try
                {
                    var data = source.GetData(format, false);
                    if (data is not null) snapshot.SetData(format, data);
                }
                catch { }
            }
            return snapshot;
        }
        catch (ExternalException) { return null; }
    }

    private static string? TryGetClipboardText()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
            catch (ExternalException) { Thread.Sleep(20); }
        }
        return null;
    }

    private static void RestoreClipboard(IDataObject snapshot)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(snapshot, true);
                return;
            }
            catch (ExternalException) { Thread.Sleep(25); }
        }
        LiteLog.Error("原剪贴板内容恢复失败");
    }

    private static void ReleaseModifierKeys()
    {
        foreach (var key in new byte[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
            keybd_event(key, 0, 0x0002, UIntPtr.Zero);
    }

    private static void SendCopy()
    {
        keybd_event(0x11, 0, 0, UIntPtr.Zero);
        keybd_event(0x43, 0, 0, UIntPtr.Zero);
        keybd_event(0x43, 0, 0x0002, UIntPtr.Zero);
        keybd_event(0x11, 0, 0x0002, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);
}
