using System.Runtime.InteropServices;

namespace Corral.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct ComPoint
{
    public int x;
    public int y;
}

internal static class ShellIds
{
    public const uint SigdnNormalDisplay = 0;
    public const uint SigdnDesktopAbsoluteParsing = 0x80028000;
    public const uint SigdnFileSystemPath = 0x80058000;
    public const uint FwfAutoArrange = 0x1;
    public const uint FwfSnapToGrid = 0x4;
    public const uint ArrangeMask = FwfAutoArrange | FwfSnapToGrid;
    public const uint SvsiPositionItem = 0x80;
    public static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
}

[ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IServiceProvider
{
    [PreserveSig]
    int QueryService(
        [In, MarshalAs(UnmanagedType.LPStruct)] Guid guidService,
        [In, MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
}

[ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    [PreserveSig] int BindToHandler(nint pbc, ref Guid bhid, ref Guid riid, out nint ppv);
    [PreserveSig] int GetParent([MarshalAs(UnmanagedType.IUnknown)] out object ppsi);
    [PreserveSig] int GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
    [PreserveSig] int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
    [PreserveSig] int Compare([MarshalAs(UnmanagedType.IUnknown)] object psi, uint hint, out int piOrder);
}

[ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellBrowser
{
    [PreserveSig] int GetWindow(out nint phwnd);
    [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enterMode);
    void InsertMenusSb();
    void SetMenuSb();
    void RemoveMenusSb();
    void SetStatusTextSb();
    void EnableModelessSb();
    void TranslateAcceleratorSb();
    void BrowseObject();
    void GetViewStateStream();
    void GetControlWindow();
    void SendControlMsg();
    [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object shellView);
}

[ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView
{
    [PreserveSig] int GetCurrentViewMode(out uint mode);
    [PreserveSig] int SetCurrentViewMode(uint mode);
    [PreserveSig] int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    [PreserveSig] int Item(int index, out nint pidl);
    [PreserveSig] int ItemCount(uint flags, out int items);
    [PreserveSig] int Items(uint flags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    [PreserveSig] int GetSelectionMarkedItem(out int item);
    [PreserveSig] int GetFocusedItem(out int item);
    [PreserveSig] int GetItemPosition(nint pidl, out ComPoint position);
    [PreserveSig] int GetSpacing(ref ComPoint point);
    [PreserveSig] int GetDefaultSpacing(out ComPoint point);
    [PreserveSig] int GetAutoArrange();
    [PreserveSig] int SelectItem(int item, uint flags);
    [PreserveSig] int SelectAndPositionItems(uint count, nint pidls, nint points, uint flags);
}

// Methods of IFolderView are repeated here. A derived ComImport interface does not
// inherit those vtable slots, so GetCurrentFolderFlags would call the wrong function.
[ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView2
{
    [PreserveSig] int GetCurrentViewMode(out uint mode);
    [PreserveSig] int SetCurrentViewMode(uint mode);
    [PreserveSig] int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    [PreserveSig] int Item(int index, out nint pidl);
    [PreserveSig] int ItemCount(uint flags, out int items);
    [PreserveSig] int Items(uint flags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    [PreserveSig] int GetSelectionMarkedItem(out int item);
    [PreserveSig] int GetFocusedItem(out int item);
    [PreserveSig] int GetItemPosition(nint pidl, out ComPoint position);
    [PreserveSig] int GetSpacing(ref ComPoint point);
    [PreserveSig] int GetDefaultSpacing(out ComPoint point);
    [PreserveSig] int GetAutoArrange();
    [PreserveSig] int SelectItem(int item, uint flags);
    [PreserveSig] int SelectAndPositionItems(uint count, nint pidls, nint points, uint flags);
    void SetGroupBy();
    void GetGroupBy();
    void SetViewProperty();
    void GetViewProperty();
    void SetTileViewProperties();
    void SetExtendedTileViewProperties();
    void SetText();
    [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
    [PreserveSig] int GetCurrentFolderFlags(out uint flags);
    void GetSortColumnCount();
    void SetSortColumns();
    void GetSortColumns();
    [PreserveSig] int GetItem(int index, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    void GetVisibleItem();
    void GetSelectedItem();
    void GetSelection();
    void GetSelectionState();
    void InvokeVerbOnSelection();
    void SetViewModeAndIconSize();
    [PreserveSig] int GetViewModeAndIconSize(out int mode, out int size);
}
