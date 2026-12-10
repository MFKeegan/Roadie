using Roadie.Library;

namespace Roadie.Tests.Library;

public class StemMixerTests
{
    [Fact]
    public void Adds_stereo_and_mono_files()
    {
        var target = new short[] { 10, 20, 30, 40 };
        StemMixer.Add(target, 2, new short[] { 1, 2, 3, 4 }, 2);
        Assert.Equal(new short[] { 11, 22, 33, 44 }, target);
        StemMixer.Add(target, 2, new short[] { 100, 200 }, 1);
        Assert.Equal(new short[] { 111, 122, 233, 244 }, target);
    }

    [Fact]
    public void Doesnt_wrap_around_when_its_too_loud()
    {
        var target = new short[] { 30000, -30000 };
        StemMixer.Add(target, 2, new short[] { 30000, -30000 }, 2);
        Assert.Equal(new[] { short.MaxValue, short.MinValue }, target);
    }

    [Fact]
    public void Stops_at_the_shorter_files_end()
    {
        var target = new short[] { 1, 1, 1, 1 };
        StemMixer.Add(target, 2, new short[] { 5, 5 }, 2);
        Assert.Equal(new short[] { 6, 6, 1, 1 }, target);
        StemMixer.Add(target, 2, new short[] { 1, 1, 1, 1, 9, 9 }, 2);
        Assert.Equal(new short[] { 7, 7, 2, 2 }, target);
    }
}
