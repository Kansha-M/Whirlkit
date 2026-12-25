using System.Runtime.InteropServices;

namespace Whirlkit.Shell;

/// <summary>
/// The text reader (OCR) built into Windows 10 and 11. It is reached through its raw interface, because the
/// ready-made bridge to the Windows Runtime weighs 24 MB and only this would use it.
/// </summary>
/// <remarks>
/// Every Windows Runtime object starts with a table of functions. The first six are always the same, so an
/// interface's own functions count from 6. The numbers below are their order in the Windows SDK.
/// </remarks>
internal static unsafe class WindowsReader
{
    private const int Own = 6;
    private const int RpcChangedMode = unchecked((int)0x80010106);

    /// <summary>The largest picture side Windows accepts.</summary>
    public static int LargestSide
    {
        get
        {
            using var engines = Factory("Windows.Media.Ocr.OcrEngine", "5BFFA85A-3384-3540-9940-699120D428A8");
            uint side;
            Check(((delegate* unmanaged<nint, uint*, int>)engines[Own])(engines, &side));
            return (int)side;
        }
    }

    /// <summary>False when Windows has no reader for any language on this PC.</summary>
    public static bool Available
    {
        get
        {
            using var engine = CreateEngine();
            return engine.Exists;
        }
    }

    /// <summary>Reads the lines of a picture given as blue, green, red and see-through bytes. Null if there is no reader.</summary>
    public static IReadOnlyList<string>? Read(byte[] pixels, int width, int height)
    {
        using var engine = CreateEngine();
        if (!engine.Exists) return null;
        using var bitmap = CreateBitmap(pixels, width, height);

        nint pending;
        Check(((delegate* unmanaged<nint, nint, nint*, int>)engine[Own])(engine, bitmap, &pending));
        using var operation = new Handle(pending);
        Wait(operation);

        nint found;
        const int getResults = Own + 2;
        Check(((delegate* unmanaged<nint, nint*, int>)operation[getResults])(operation, &found));
        using var result = new Handle(found);

        nint list;
        Check(((delegate* unmanaged<nint, nint*, int>)result[Own])(result, &list));
        using var lines = new Handle(list);
        var read = new List<string>();
        for (uint index = 0; index < Count(lines); index++)
        {
            using var line = At(lines, index);
            nint text;
            const int getText = Own + 1;
            Check(((delegate* unmanaged<nint, nint*, int>)line[getText])(line, &text));
            read.Add(TakeString(text));
        }

        return read;
    }

    /// <summary>One for the languages the user reads, or else for any language there is.</summary>
    private static Handle CreateEngine()
    {
        using var engines = Factory("Windows.Media.Ocr.OcrEngine", "5BFFA85A-3384-3540-9940-699120D428A8");
        nint engine;
        const int languages = Own + 1, fromLanguage = Own + 3, fromUser = Own + 4;
        Check(((delegate* unmanaged<nint, nint*, int>)engines[fromUser])(engines, &engine));
        if (engine != 0) return new Handle(engine);

        nint list;
        Check(((delegate* unmanaged<nint, nint*, int>)engines[languages])(engines, &list));
        using var available = new Handle(list);
        for (uint index = 0; index < Count(available) && engine == 0; index++)
        {
            using var language = At(available, index);
            Check(((delegate* unmanaged<nint, nint, nint*, int>)engines[fromLanguage])(engines, language, &engine));
        }

        return new Handle(engine);
    }

    private static Handle CreateBitmap(byte[] pixels, int width, int height)
    {
        nint buffer, bitmap;
        const int fromBytes = Own + 3;
        using (var buffers = Factory("Windows.Security.Cryptography.CryptographicBuffer", "320B7E22-3CB0-4CDF-8663-1D28910065EB"))
            fixed (byte* first = pixels) Check(((delegate* unmanaged<nint, uint, byte*, nint*, int>)buffers[fromBytes])(buffers, (uint)pixels.Length, first, &buffer));

        using var source = new Handle(buffer);
        const int copyFromBuffer = Own + 3, bgra8 = 87;
        using var bitmaps = Factory("Windows.Graphics.Imaging.SoftwareBitmap", "DF0385DB-672F-4A9D-806E-C2442F343E86");
        Check(((delegate* unmanaged<nint, nint, int, int, int, nint*, int>)bitmaps[copyFromBuffer])(bitmaps, source, bgra8, width, height, &bitmap));
        return new Handle(bitmap);
    }

    private static void Wait(Handle operation)
    {
        const int started = 0, completed = 1, getStatus = Own + 1, getError = Own + 2;
        using var info = operation.As("00000036-0000-0000-C000-000000000046");
        int status;
        do
        {
            Check(((delegate* unmanaged<nint, int*, int>)info[getStatus])(info, &status));
            if (status == started) Thread.Sleep(5);
        }
        while (status == started);

        if (status == completed) return;
        int error;
        Check(((delegate* unmanaged<nint, int*, int>)info[getError])(info, &error));
        Check(error);
    }

    private static Handle At(Handle list, uint index)
    {
        nint item;
        Check(((delegate* unmanaged<nint, uint, nint*, int>)list[Own])(list, index, &item));
        return new Handle(item);
    }

    private static uint Count(Handle list)
    {
        uint count;
        Check(((delegate* unmanaged<nint, uint*, int>)list[Own + 1])(list, &count));
        return count;
    }

    private static Handle Factory(string name, string type)
    {
        // Harmless if the thread is set up already, in this or the other way.
        var ready = RoInitialize(1);
        if (ready < 0 && ready != RpcChangedMode) Check(ready);

        Check(WindowsCreateString(name, name.Length, out var text));
        try
        {
            var id = new Guid(type);
            Check(RoGetActivationFactory(text, ref id, out var factory));
            return new Handle(factory);
        }
        finally
        {
            _ = WindowsDeleteString(text);
        }
    }

    private static string TakeString(nint text)
    {
        var letters = WindowsGetStringRawBuffer(text, out var length);
        var read = Marshal.PtrToStringUni(letters, (int)length);
        _ = WindowsDeleteString(text);
        return read;
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result, -1);

    /// <summary>Owns one Windows Runtime object. Indexing gives the address of a function in its table.</summary>
    private readonly ref struct Handle(nint address)
    {
        private readonly nint _address = address;

        public bool Exists => _address != 0;

        public nint this[int function] => (*(nint**)_address)[function];

        public static implicit operator nint(Handle handle) => handle._address;

        public Handle As(string type)
        {
            var id = new Guid(type);
            Check(Marshal.QueryInterface(_address, in id, out var other));
            return new Handle(other);
        }

        public void Dispose()
        {
            if (Exists) Marshal.Release(_address);
        }
    }

    [DllImport("combase.dll")]
    private static extern int RoInitialize(int threads);

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(nint name, ref Guid type, out nint factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string text, int length, out nint made);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(nint text);

    [DllImport("combase.dll")]
    private static extern nint WindowsGetStringRawBuffer(nint text, out uint length);
}
