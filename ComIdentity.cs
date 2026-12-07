using System;
using System.Runtime.InteropServices;

namespace VietSpell.Probe
{
    internal static class ComIdentity
    {
        // Compare canonical IUnknowns on Word's STA, not managed wrappers, filenames, or bare HWNDs.
        internal static bool Same(object left, object right)
        {
            if (left == null || right == null)
                return false;
            IntPtr first = Marshal.GetIUnknownForObject(left);
            try
            {
                IntPtr second = Marshal.GetIUnknownForObject(right);
                try { return first == second; }
                finally { Marshal.Release(second); }
            }
            finally
            {
                Marshal.Release(first);
            }
        }
    }
}
