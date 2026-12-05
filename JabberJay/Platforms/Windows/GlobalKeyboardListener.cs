using System.Runtime.InteropServices;
using Windows.System;

namespace JabberJay.Platforms.Windows;

public class GlobalKeyboardListener : IDisposable
{
  private const int WH_KEYBOARD_LL = 13;
  private const int WM_KEYDOWN = 0x0100;
  private IntPtr _hookID = IntPtr.Zero;
  private readonly HookProc _hookProc;
  private GCHandle _hookProcHandle;
  private readonly Action<VirtualKey> _keyPressHandler;
  private bool _disposed;

  public GlobalKeyboardListener(Action<VirtualKey> keyPressAction)
  {
    _keyPressHandler = keyPressAction;
    _hookProc = HookCallback;
    _hookProcHandle = GCHandle.Alloc(_hookProc);
    _hookID = SetHook(_hookProc);
    if (_hookID == IntPtr.Zero && _hookProcHandle.IsAllocated)
    {
      _hookProcHandle.Free();
    }
  }

  private IntPtr SetHook(HookProc proc)
  {
    using (System.Diagnostics.ProcessModule? module = System.Diagnostics.Process.GetCurrentProcess().MainModule)
    {
      IntPtr moduleHandle = module != null ? GetModuleHandle(module.ModuleName) : IntPtr.Zero;
      return SetWindowsHookEx(WH_KEYBOARD_LL, proc, moduleHandle, 0);
    }
  }

  private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
  {
    if (!_disposed && nCode >= 0 && wParam == (IntPtr)WM_KEYDOWN)
    {
      int vkCode = Marshal.ReadInt32(lParam);
      VirtualKey key = (VirtualKey)vkCode;
      _keyPressHandler(key);
    }
    return CallNextHookEx(_hookID, nCode, wParam, lParam);
  }

  public void Dispose()
  {
    if (_disposed) return;
    _disposed = true;

    if (_hookID != IntPtr.Zero)
    {
      UnhookWindowsHookEx(_hookID);
      _hookID = IntPtr.Zero;
    }

    if (_hookProcHandle.IsAllocated)
    {
      _hookProcHandle.Free();
    }

    GC.SuppressFinalize(this);
  }
 
  private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
  
  [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
  private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

  [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool UnhookWindowsHookEx(IntPtr hhk);

  [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
  private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

  [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
  private static extern IntPtr GetModuleHandle(string lpModuleName);
}