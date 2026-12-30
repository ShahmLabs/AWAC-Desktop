using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("AWAC model status and commands")]
[assembly: AssemblyProduct("AWAC")]

static class ModelBridge
{
    [DllImport(@"C:\Program Files\Python313\python313.dll", CallingConvention = CallingConvention.Cdecl,
        CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int Py_Main(int argc, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] argv);

    static int Main(string[] args)
    {
        if (!(args.Length == 1 && (args[0] == "stream" || args[0] == "observe")) &&
            !(args.Length == 2 && args[0] == "command")) return 2;
        var argv = new[] { @"C:\Program Files\Python313\python.exe", "-I", "-S", "-B", "-u",
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Client", "bridge.py") };
        int offset = argv.Length;
        Array.Resize(ref argv, offset + args.Length);
        args.CopyTo(argv, offset);
        return Py_Main(argv.Length, argv);
    }
}
