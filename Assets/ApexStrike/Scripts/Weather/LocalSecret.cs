using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 把玩家輸入的授權碼存在自己的電腦：用 Windows 內建的 DPAPI 加密後放進 PlayerPrefs，
    /// 只有同一個 Windows 使用者解得開，不會出現在遊戲資料夾、設定檔或 Log。
    /// 非 Windows 平台沒有 DPAPI → 不儲存，只在這次執行有效。
    /// </summary>
    public static class LocalSecret
    {
        public static bool Save(string name, string value)
        {
            string enc = Protect(value);
            if (enc == null) return false;
            PlayerPrefs.SetString(name, enc);
            PlayerPrefs.Save();
            return true;
        }

        public static string Load(string name)
        {
            string enc = PlayerPrefs.GetString(name, "");
            return enc.Length == 0 ? null : Unprotect(enc);
        }

        public static void Delete(string name)
        {
            PlayerPrefs.DeleteKey(name);
            PlayerPrefs.Save();
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential)] struct Blob { public int size; public IntPtr data; }
        const int NoUi = 1;   // CRYPTPROTECT_UI_FORBIDDEN

        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptProtectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref Blob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        static byte[] Run(byte[] bytes, bool protect)
        {
            var input = new Blob { size = bytes.Length, data = Marshal.AllocHGlobal(bytes.Length) };
            try
            {
                Marshal.Copy(bytes, 0, input.data, bytes.Length);
                Blob output;
                bool ok = protect ? CryptProtectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoUi, out output)
                                  : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoUi, out output);
                if (!ok) return null;
                var r = new byte[output.size];
                Marshal.Copy(output.data, r, 0, r.Length);
                LocalFree(output.data);
                return r;
            }
            finally { Marshal.FreeHGlobal(input.data); }
        }

        public static string Protect(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            try { var b = Run(Encoding.UTF8.GetBytes(s), true); return b == null ? null : Convert.ToBase64String(b); }
            catch (Exception) { return null; }
        }

        public static string Unprotect(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            try { var b = Run(Convert.FromBase64String(s), false); return b == null ? null : Encoding.UTF8.GetString(b); }
            catch (Exception) { return null; }
        }
#else
        public static string Protect(string s) => null;
        public static string Unprotect(string s) => null;
#endif
    }
}
