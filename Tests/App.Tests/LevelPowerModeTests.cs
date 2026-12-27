namespace Percentage.App.Tests;

public sealed class LevelPowerModeTests
{
    private readonly Dictionary<bool, Guid> _modes = new()
    {
        [true] = PowerMode.Balanced, [false] = PowerMode.BestPerformance
    };

    private LevelPowerMode _levelPowerMode;
    private string _saved = "";

    public LevelPowerModeTests() => _levelPowerMode = Create();

    private LevelPowerMode Create() => new(isOnBattery => _modes[isOnBattery],
        (isOnBattery, mode) => _modes[isOnBattery] = mode);

    private void Update(Guid? wanted, bool isOnBattery) =>
        _saved = _levelPowerMode.Update(wanted, isOnBattery, _saved);

    [Fact]
    public void The_mode_of_the_user_comes_back_after_the_level()
    {
        Update(PowerMode.BestEfficiency, true);
        Assert.Equal(PowerMode.BestEfficiency, _modes[true]);

        // Another level first, then the charger.
        Update(PowerMode.BestPerformance, true);
        Assert.Equal(PowerMode.BestPerformance, _modes[true]);
        Update(null, false);

        Assert.Equal((PowerMode.Balanced, PowerMode.BestPerformance), (_modes[true], _modes[false]));
        Assert.Equal("", _saved);
    }

    [Fact]
    public void The_mode_of_the_user_comes_back_after_a_restart()
    {
        Update(PowerMode.BestEfficiency, true);
        _levelPowerMode = Create();

        Update(null, false);

        Assert.Equal(PowerMode.Balanced, _modes[true]);
    }

    [Fact]
    public void A_mode_that_the_user_chooses_during_the_level_stays()
    {
        Update(PowerMode.BestEfficiency, true);
        _modes[true] = PowerMode.BestPerformance;

        Update(PowerMode.BestEfficiency, true);
        Assert.Equal(PowerMode.BestPerformance, _modes[true]);
        Update(null, true);
        Assert.Equal(PowerMode.BestPerformance, _modes[true]);
    }

    [Fact]
    public void The_mode_of_the_user_comes_back_after_a_power_plan_without_power_modes()
    {
        var isHidden = false;
        _levelPowerMode = new LevelPowerMode(isOnBattery => isHidden ? null : _modes[isOnBattery],
            (isOnBattery, mode) => _modes[isOnBattery] = mode);
        Update(PowerMode.BestEfficiency, true);

        isHidden = true;
        Update(null, false);
        isHidden = false;
        Update(null, false);

        Assert.Equal((PowerMode.Balanced, ""), (_modes[true], _saved));

        // The same for a level that starts meanwhile.
        isHidden = true;
        Update(PowerMode.BestEfficiency, true);
        isHidden = false;
        Update(PowerMode.BestEfficiency, true);

        Assert.Equal(PowerMode.BestEfficiency, _modes[true]);
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("null")]
    public void A_damaged_saved_mode_is_ignored(string saved)
    {
        _saved = saved;
        Update(PowerMode.BestEfficiency, true);
        Update(null, true);

        Assert.Equal((PowerMode.Balanced, ""), (_modes[true], _saved));
    }

    [Fact]
    public void Nothing_happens_without_power_modes()
    {
        var levelPowerMode = new LevelPowerMode(_ => null, (_, _) => Assert.Fail());

        Assert.Equal("", levelPowerMode.Update(PowerMode.BestEfficiency, true, ""));
    }
}
