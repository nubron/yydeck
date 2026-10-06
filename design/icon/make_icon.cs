// YYDeck.ico 생성 도구. Dex.cs의 ChickenIcon.Create(size)를 리플렉션으로 불러 실행 중 아이콘과 같은 그림으로 .ico를 만든다.
// 빌드: csc /nologo /out:make_icon.exe /r:System.Drawing.dll make_icon.cs
// 실행: make_icon.exe <YYDeck exe 경로> <출력 .ico> <PNG 폴더>
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

static class MakeIcon
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    static int Main(string[] args)
    {
        Assembly asm = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        Type t = asm.GetType("ChickenIcon", true);
        MethodInfo create = t.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        MethodInfo render = t.GetMethod("Render", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        int[] sizes = { 16, 24, 32, 48, 256 };
        var pngs = new byte[sizes.Length][];
        for (int i = 0; i < sizes.Length; i++)
        {
            int s = sizes[i];
            IntPtr h = (IntPtr)create.Invoke(null, new object[] { s });
            using (Icon ic = Icon.FromHandle(h))
            using (Bitmap b = ic.ToBitmap()) // 32bpp 알파 아이콘은 알파를 그대로 가져온다
            {
                if (b.Width != s || b.Height != s) throw new Exception("size mismatch " + s);
                // 확인: Render(size)의 원본 그림과 픽셀이 같은지
                if (render != null)
                    using (var r = (Bitmap)render.Invoke(null, new object[] { s }))
                    {
                        int diff = 0;
                        for (int y = 0; y < s; y++) for (int x = 0; x < s; x++) if (r.GetPixel(x, y) != b.GetPixel(x, y)) diff++;
                        Console.WriteLine("size " + s + ": pixels differing from Render = " + diff);
                    }
                using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); pngs[i] = ms.ToArray(); }
                File.WriteAllBytes(Path.Combine(args[2], "chicken-" + s + ".png"), pngs[i]);
            }
            DestroyIcon(h);
        }
        using (var w = new BinaryWriter(File.Create(args[1])))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); // ICONDIR
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) // ICONDIRENTRY (256은 0으로 적는다)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                w.Write(pngs[i].Length); w.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (byte[] p in pngs) w.Write(p);
        }
        Console.WriteLine("wrote " + args[1]);
        return 0;
    }
}
