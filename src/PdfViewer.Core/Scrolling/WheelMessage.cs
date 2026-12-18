namespace PdfViewer.Core.Scrolling;

/// <summary>
/// A wheel window message (WM_MOUSEWHEEL / WM_MOUSEHWHEEL) decoded from its parameters, as a window hook receives
/// them (phase J1). Pure, so the bit handling is testable without a window:
/// <list type="bullet">
/// <item>wParam: the signed wheel delta in the high word of the low 32 bits (GET_WHEEL_DELTA_WPARAM), the key state
/// (MK_SHIFT, MK_CONTROL, …) in the low word.</item>
/// <item>lParam: the pointer position in <b>screen</b> pixels, x in the low word and y in the high word, both signed
/// (GET_X_LPARAM / GET_Y_LPARAM): monitors left of or above the primary one have negative coordinates.</item>
/// </list>
/// Only the low 32 bits count; on 64-bit Windows the upper half may be sign-extended.
/// </summary>
public readonly record struct WheelMessage(int Delta, int KeyState, int ScreenX, int ScreenY)
{
    public const int WmMouseWheel = 0x020A;
    public const int WmMouseHWheel = 0x020E;

    /// <summary>MK_SHIFT.</summary>
    public const int KeyShift = 0x0004;

    /// <summary>MK_CONTROL.</summary>
    public const int KeyControl = 0x0008;

    public bool Shift => (KeyState & KeyShift) != 0;

    public bool Control => (KeyState & KeyControl) != 0;

    public static WheelMessage Decode(long wParam, long lParam)
    {
        var w = unchecked((uint)wParam);
        var l = unchecked((uint)lParam);
        return new WheelMessage(
            Delta: unchecked((short)(w >> 16)),
            KeyState: (int)(w & 0xFFFF),
            ScreenX: unchecked((short)(l & 0xFFFF)),
            ScreenY: unchecked((short)(l >> 16)));
    }
}
