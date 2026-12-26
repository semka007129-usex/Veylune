using System.Runtime.InteropServices;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace Veylune.Services;

/// <summary>
/// «Отправить по Bluetooth»: файлы передаются стандартному мастеру Windows «Передача файлов через Bluetooth»
/// (fsquirt.exe) так же, как это делает проводник в меню «Отправить → Устройство Bluetooth».
/// Мастер сам предложит выбрать телефон или другое устройство.
/// </summary>
public static class BluetoothSend
{
    public static void Send(IList<Track> tracks)
    {
        var files = tracks.Select(t => t.Path).Where(File.Exists).ToList();
        var w = UI.MainWindow.Instance;
        if (files.Count == 0) { w.Toast(G.Error, L.T("Файл не найден")); return; }
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "fsquirt.exe");
        if (!File.Exists(exe))
        {
            w.Toast(G.Error, L.T("В этой версии Windows нет передачи файлов через Bluetooth"));
            return;
        }
        try
        {
            if (DropOn(exe, files))
            {
                w.Toast(G.Bluetooth, L.T("Открыт мастер Bluetooth — выберите устройство, на которое отправить"));
                return;
            }
        }
        catch (Exception ex) { Paths.Log(ex, "bluetooth drop"); }
        try
        {
            // Запасной путь: мастер с файлами в командной строке
            var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var f in files) psi.ArgumentList.Add(f);
            System.Diagnostics.Process.Start(psi);
            w.Toast(G.Bluetooth, L.T("Открыт мастер Bluetooth — выберите устройство, на которое отправить"));
        }
        catch (Exception ex)
        {
            Paths.Log(ex, "bluetooth");
            w.Toast(G.Error, L.T("Не удалось открыть передачу по Bluetooth"));
        }
    }

    /// <summary>«Бросить» файлы на программу через оболочку Windows (как перетаскивание в проводнике).</summary>
    static bool DropOn(string target, List<string> files)
    {
        var pidls = new List<IntPtr>();
        IntPtr targetPidl = IntPtr.Zero, dropPtr = IntPtr.Zero, dataPtr = IntPtr.Zero;
        object? folderObj = null;
        try
        {
            foreach (var f in files)
            {
                if (SHParseDisplayName(f, IntPtr.Zero, out var p, 0, out _) == 0 && p != IntPtr.Zero) pidls.Add(p);
            }
            if (pidls.Count == 0) return false;
            var iidData = typeof(ComDataObject).GUID;
            if (SHCreateDataObject(IntPtr.Zero, (uint)pidls.Count, pidls.ToArray(), IntPtr.Zero, ref iidData, out dataPtr) != 0 || dataPtr == IntPtr.Zero) return false;
            var data = (ComDataObject)Marshal.GetObjectForIUnknown(dataPtr);

            if (SHParseDisplayName(target, IntPtr.Zero, out targetPidl, 0, out _) != 0 || targetPidl == IntPtr.Zero) return false;
            var iidFolder = typeof(IShellFolder).GUID;
            if (SHBindToParent(targetPidl, ref iidFolder, out folderObj, out var child) != 0 || folderObj is not IShellFolder folder) return false;
            var iidDrop = typeof(IDropTarget).GUID;
            var hwnd = new System.Windows.Interop.WindowInteropHelper(UI.MainWindow.Instance).Handle;
            folder.GetUIObjectOf(hwnd, 1, [child], ref iidDrop, IntPtr.Zero, out dropPtr);
            if (dropPtr == IntPtr.Zero) return false;
            var drop = (IDropTarget)Marshal.GetObjectForIUnknown(dropPtr);
            var pt = new POINTL();
            var effect = 7; // копировать | переместить | ссылка
            drop.DragEnter(data, 1, pt, ref effect);
            if (effect == 0) { drop.DragLeave(); return false; }
            drop.Drop(data, 1, pt, ref effect);
            return true;
        }
        finally
        {
            foreach (var p in pidls) Marshal.FreeCoTaskMem(p);
            if (targetPidl != IntPtr.Zero) Marshal.FreeCoTaskMem(targetPidl);
            if (dropPtr != IntPtr.Zero) Marshal.Release(dropPtr);
            if (dataPtr != IntPtr.Zero) Marshal.Release(dataPtr);
            if (folderObj is not null) try { Marshal.ReleaseComObject(folderObj); } catch { }
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct POINTL { public int X, Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHParseDisplayName(string name, IntPtr bindCtx, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("shell32.dll")]
    static extern int SHBindToParent(IntPtr pidl, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv, out IntPtr ppidlLast);

    [DllImport("shell32.dll")]
    static extern int SHCreateDataObject(IntPtr pidlFolder, uint cidl, IntPtr[] apidl, IntPtr pdtInner, ref Guid riid, out IntPtr ppv);

    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, out uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
        void EnumObjects(IntPtr hwnd, int grfFlags, out IntPtr ppenumIDList);
        void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        void BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        void CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
        void GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);
        void GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr rgfReserved, out IntPtr ppv);
        void GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
        void SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
    }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDropTarget
    {
        void DragEnter([MarshalAs(UnmanagedType.Interface)] ComDataObject pDataObj, int grfKeyState, POINTL pt, ref int pdwEffect);
        void DragOver(int grfKeyState, POINTL pt, ref int pdwEffect);
        void DragLeave();
        void Drop([MarshalAs(UnmanagedType.Interface)] ComDataObject pDataObj, int grfKeyState, POINTL pt, ref int pdwEffect);
    }
}
