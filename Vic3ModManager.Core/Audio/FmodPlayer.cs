using System.Runtime.InteropServices;

namespace Vic3ModManager.Audio;

// Only the audio-host process loads the game's native library.
internal sealed class FmodPlayer : IDisposable
{
    private readonly IntPtr library;
    private readonly Dictionary<string, Delegate> functions = new(StringComparer.Ordinal);
    private IntPtr system, sound, channel;
    private bool paused;
    private uint length, position, loopStart, loopEnd;
    private float volume = 0.25f;
    public string Version { get; }

    public FmodPlayer(string libraryPath, bool offline = false)
    {
        library = NativeLibrary.Load(libraryPath);
        try
        {
            foreach (string name in new[] { "FMOD_System_Create", "FMOD_System_GetVersion", "FMOD_System_Init", "FMOD_System_Update", "FMOD_System_CreateStream", "FMOD_System_PlaySound", "FMOD_System_Release", "FMOD_Sound_GetLength", "FMOD_Sound_Release", "FMOD_Channel_SetPaused", "FMOD_Channel_IsPlaying", "FMOD_Channel_SetPosition", "FMOD_Channel_GetPosition", "FMOD_Channel_SetVolume", "FMOD_Channel_Stop" })
                if (!NativeLibrary.TryGetExport(library, name, out _)) throw new MissingMethodException(Tr("MissingFmodFunction", name));
            Check(Get<CreateSystem>("FMOD_System_Create")(out system, 0x00020200), "InitializeFmod");
            Check(Get<GetUInt>("FMOD_System_GetVersion")(system, out uint version), "ReadFmodVersion");
            Version = $"{version >> 16:X}.{(version >> 8) & 0xff:X2}.{version & 0xff:X2}";
            if ((version >> 8) != 0x0202)
                throw new NotSupportedException(Tr("FmodVersion", Version));
            if (offline) Check(Get<SetInt>("FMOD_System_SetOutput")(system, 2), "SilentFmod");
            Check(Get<InitSystem>("FMOD_System_Init")(system, 32, 0, IntPtr.Zero), "OpenAudioDevice");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Open(string source)
    {
        string path = Path.GetFullPath(source);
        ReleaseSound();
        loopStart = loopEnd = 0;
        if (!File.Exists(path)) throw new FileNotFoundException(Tr("AudioNotFound"), path);
        int result = Get<CreateStream>("FMOD_System_CreateStream")(system, path, 0x8, IntPtr.Zero, out sound);
        if (result != 0)
            throw new IOException(Tr("FmodStreamError", result));
        Check(Get<GetTime>("FMOD_Sound_GetLength")(sound, out length, 1), "ReadDuration");
        position = 0;
    }

    public void Play()
    {
        EnsureSound();
        EnsureChannel();
        Check(Get<SetInt>("FMOD_Channel_SetPaused")(channel, 0), "PlayAudio");
        paused = false;
    }

    public void Switch(string path, float level)
    {
        Update();
        bool active = channel != IntPtr.Zero;
        bool playing = active && !paused;
        uint at = position;
        uint start = loopStart, end = loopEnd;
        Open(path);
        if (end > start) SetLoop(start, Math.Min(end, length));
        SetVolume(level);
        if (active) Seek(at);
        if (playing) Play();
    }

    // FMOD_OPENONLY permits raw decoder reads without routing the track to a speaker.
    public FmodMeasurement Measure(string path, string identity)
    {
        Check(Get<CreateStream>("FMOD_System_CreateSound")(system, Path.GetFullPath(path), 0x2000, IntPtr.Zero, out sound), "OpenVorbis");
        Check(Get<GetFormat>("FMOD_Sound_GetFormat")(sound, out _, out int format, out int channels, out int bits), "ReadPcm");
        if (format != 2 || bits != 16 || channels <= 0) throw new InvalidDataException(Tr("ExpectedPcm"));
        long samples = 0, fullScale = 0;
        var buffer = new short[8192 * channels];
        var clippedFrames = new List<long>();
        var read = Get<ReadData>("FMOD_Sound_ReadData");
        while (true)
        {
            int result = read(sound, buffer, (uint)buffer.Length * 2, out uint bytes);
            if (result != 16) Check(result, "DecodeSamples"); // FMOD_ERR_FILE_EOF can include a partial buffer.
            for (int i = 0; i < bytes / 2; i++)
            {
                if (buffer[i] is not (short.MinValue or short.MaxValue)) continue;
                fullScale++;
                long frame = (samples + i) / channels;
                if (clippedFrames.Count == 0 || frame - clippedFrames[^1] >= 1024) clippedFrames.Add(frame);
            }
            samples += bytes / 2;
            if (result == 16 || bytes == 0) break;
        }
        if (samples == 0) throw new InvalidDataException(Tr("NoDecodedAudio"));
        return new(Version, identity, samples, fullScale, clippedFrames.ToArray());
    }

    public void Pause()
    {
        if (channel == IntPtr.Zero) return;
        Check(Get<SetInt>("FMOD_Channel_SetPaused")(channel, 1), "PauseAudio");
        paused = true;
    }

    public void Seek(uint milliseconds)
    {
        EnsureSound();
        EnsureChannel();
        position = loopEnd > loopStart && milliseconds >= loopEnd ? loopStart :
            Math.Min(milliseconds, length == 0 ? 0 : length - 1);
        Check(Get<SetTime>("FMOD_Channel_SetPosition")(channel, position, 1), "SeekAudio");
    }

    // The host accepts an exclusive end in milliseconds. Let FMOD repeat the stream
    // independently of the UI timer, including when a channel is recreated after Stop.
    public void SetLoop(uint start, uint end)
    {
        EnsureSound();
        if (end != 0 && (start >= end || end > length)) throw new ArgumentOutOfRangeException(nameof(end));
        loopStart = start;
        loopEnd = end;
        if (channel == IntPtr.Zero) return;
        ApplyLoop();
        // Re-seek to flush any stream data buffered before the loop was changed.
        Seek(end > start && position >= end ? start : position);
    }

    private void ApplyLoop()
    {
        bool enabled = loopEnd > loopStart;
        Check(Get<SetInt>("FMOD_Channel_SetMode")(channel, enabled ? 2 : 1), "LoopMode");
        if (!enabled) return;
        Check(Get<SetLoopPoints>("FMOD_Channel_SetLoopPoints")(channel, loopStart, 1, loopEnd - 1, 1), "LoopPoints");
        Check(Get<SetInt>("FMOD_Channel_SetLoopCount")(channel, -1), "RepeatAudio");
    }

    public void SetVolume(float value)
    {
        volume = Math.Clamp(value, 0f, 1f);
        if (channel != IntPtr.Zero) Check(Get<SetFloat>("FMOD_Channel_SetVolume")(channel, volume), "SetVolume");
    }

    public void Stop()
    {
        if (channel != IntPtr.Zero) Get<HandleCall>("FMOD_Channel_Stop")(channel);
        channel = IntPtr.Zero;
        paused = false;
        position = 0;
    }

    public void Update()
    {
        Check(Get<HandleCall>("FMOD_System_Update")(system), "UpdateDevice");
        if (channel == IntPtr.Zero) return;
        if (Get<GetInt>("FMOD_Channel_IsPlaying")(channel, out int playing) != 0 || playing == 0)
        {
            channel = IntPtr.Zero;
            paused = false;
            position = 0;
        }
        else if (Get<GetTime>("FMOD_Channel_GetPosition")(channel, out uint current, 1) == 0) position = current;
    }

    public FmodReply Status() => new(true, null, Version, sound == IntPtr.Zero ? "Empty" : channel == IntPtr.Zero ? "Stopped" : paused ? "Paused" : "Playing", position, length);

    private void EnsureSound()
    {
        if (sound == IntPtr.Zero) throw new InvalidOperationException(Tr("ChooseAudioFirst"));
    }

    private void EnsureChannel()
    {
        if (channel != IntPtr.Zero) return;
        Check(Get<PlaySound>("FMOD_System_PlaySound")(system, sound, IntPtr.Zero, 1, out channel), "StartAudio");
        paused = true;
        SetVolume(volume);
        if (loopEnd > loopStart) ApplyLoop();
    }

    private void ReleaseSound()
    {
        Stop();
        if (sound != IntPtr.Zero) Get<HandleCall>("FMOD_Sound_Release")(sound);
        sound = IntPtr.Zero;
        length = 0;
    }

    public void Dispose()
    {
        if (system != IntPtr.Zero)
        {
            ReleaseSound();
            Get<HandleCall>("FMOD_System_Release")(system);
            system = IntPtr.Zero;
        }
        NativeLibrary.Free(library);
    }

    private T Get<T>(string name) where T : Delegate
    {
        if (!functions.TryGetValue(name, out Delegate? function))
            functions[name] = function = Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
        return (T)function;
    }

    private static void Check(int result, string operationKey)
    {
        if (result != 0) throw new IOException(Tr("FmodOperationError", Tr(operationKey), result) +
            (result == 20 ? Tr("IncompatibleApi") : string.Empty));
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateSystem(out IntPtr system, uint headerVersion);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetFormat(IntPtr sound, out int type, out int format, out int channels, out int bits);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ReadData(IntPtr sound, [Out] short[] data, uint length, out uint read);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitSystem(IntPtr system, int channels, uint flags, IntPtr extra);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int HandleCall(IntPtr handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetUInt(IntPtr handle, out uint value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetInt(IntPtr handle, out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetInt(IntPtr handle, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetFloat(IntPtr handle, float value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetTime(IntPtr handle, out uint value, uint unit);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetLoopPoints(IntPtr handle, uint start, uint startUnit, uint end, uint endUnit);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetTime(IntPtr handle, uint value, uint unit);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateStream(IntPtr system, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint mode, IntPtr extra, out IntPtr sound);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PlaySound(IntPtr system, IntPtr sound, IntPtr group, int paused, out IntPtr channel);
}
