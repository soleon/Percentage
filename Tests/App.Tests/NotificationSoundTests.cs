using System.IO;

namespace Percentage.App.Tests;

public sealed class NotificationSoundTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Alarm02.wav")]
    [InlineData("https://localhost/Alarm02.wav")]
    [InlineData(@"\\localhost\share\Alarm02.wav")]
    [InlineData("//localhost/share/Alarm02.wav")]
    [InlineData("file:///%5C%5Clocalhost%5Cshare%5CAlarm02.wav")]
    [InlineData(@"\\?\C:\Windows\Media\Alarm02.wav")]
    public void Only_files_on_this_PC_are_played(string file) =>
        Assert.Throws<InvalidOperationException>(() => NotificationSound.Play(file));

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\a|b?.wav")]
    [InlineData("C:\\a\0b.wav")]
    [InlineData(@"1:\a.wav")]
    [InlineData(@"C:\System Volume Information\a.wav")]
    public void A_damaged_path_leaves_the_sound_to_Windows(string file) =>
        Assert.Null(NotificationSound.TryPlay(file, true));

    [Fact]
    public void An_alarm_rings_until_its_end_or_another_alarm()
    {
        var file = Path.GetTempFileName();
        try
        {
            // A tenth of a second of silence.
            File.WriteAllBytes(file,
            [
                .. "RIFF"u8, 0x44, 3, 0, 0, .. "WAVEfmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, 0x40, 0x1F, 0, 0, 0x40, 0x1F, 0, 0, 1, 0, 8, 0,
                .. "data"u8, 0x20, 3, 0, 0, .. Enumerable.Repeat((byte)128, 800)
            ]);
            var first = NotificationSound.Play(file, true);
            Assert.True(NotificationSound.IsAlarmRinging);

            // Another notification plays a sound of Windows, and the alarm goes on.
            Assert.Null(NotificationSound.TryPlay(file, false));
            Assert.True(NotificationSound.IsAlarmRinging);

            _ = NotificationSound.Play(file, true);
            first.Stop();
            Assert.True(NotificationSound.IsAlarmRinging);

            // An alarm with a sound of Windows ends it too.
            Assert.Null(NotificationSound.TryPlay(null, true));
            Assert.False(NotificationSound.IsAlarmRinging);

            _ = NotificationSound.Play(file, true);
            NotificationSound.StopAlarm();
            Assert.False(NotificationSound.IsAlarmRinging);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Another_file_or_a_missing_one_leaves_the_sound_to_Windows()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "This is not a WAV file.");
            Assert.Throws<InvalidOperationException>(() => NotificationSound.Play(file));
        }
        finally
        {
            File.Delete(file);
        }

        Assert.Throws<FileNotFoundException>(() => NotificationSound.Play(file));
        Assert.Null(NotificationSound.TryPlay(file, true));
        Assert.Null(NotificationSound.TryPlay(null, true));
    }
}
