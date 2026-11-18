namespace Limelight.Core;

/// <summary>
/// Limits how many speech programs run at one time on the computer, for all Limelight programs together. Each
/// speech program loads a model of some hundred megabytes. Many checks of long talks at the same time, each with
/// its own speech program, use all the memory of a computer.
/// </summary>
public static class SpeechSlots
{
    /// <summary>The number of speech programs that can run at one time.</summary>
    public const int Count = 2;

    /// <summary>
    /// Waits for a free slot and takes it. The result gives the slot back when it is disposed. A slot is a file
    /// that one program has open with no share. The system gives the file back when a program stops, also when
    /// the program stops with no clean end.
    /// </summary>
    public static IDisposable Take() => Take(Piper.Cache);

    /// <param name="folder">The folder of the slot files.</param>
    public static IDisposable Take(string folder)
    {
        Directory.CreateDirectory(folder);
        while (true)
        {
            for (var slot = 0; slot < Count; slot++)
            {
                try
                {
                    return new FileStream(Path.Combine(folder, $"speech-{slot}.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException)
                {
                    // A different program has this slot.
                }
            }
            Thread.Sleep(100);
        }
    }
}
