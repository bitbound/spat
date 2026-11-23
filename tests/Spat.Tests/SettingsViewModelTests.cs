using Microsoft.Extensions.Logging;
using Spat.Libraries.Core.Settings;
using Spat.Services;
using Spat.ViewModels;

namespace Spat.Tests;

public class SettingsViewModelTests
{
    private static SettingsViewModel Create(ISettingsService settings)
    {
        var logLevel = new LogLevelSwitch(LogLevel.Information);

        return new SettingsViewModel(
            settings,
            new FakeAudioDeviceEnumerator(),
            new FakeSpeechToTextClient(),
            new FakeAutostartService(),
            new FakeCertificateTrustService(),
            new FileLoggerProvider(Path.Combine(Path.GetTempPath(), "spat-test-logs"), logLevel),
            logLevel);
    }

    [Fact]
    public async Task InitializeAsync_WhenSettingsHaveValues_FillsNumericFields()
    {
        var settings = TestSettings.Create(new InMemoryFileStore(), new AppSettings
        {
            HistoryItemsToKeep = 17,
            MaximumRecordingSeconds = 42,
            SilenceRmsThreshold = 0.004f,
            TypingDelayMs = 7,
        });
        var viewModel = Create(settings);

        await viewModel.InitializeAsync();

        Assert.Equal("17", viewModel.HistoryItemsToKeep);
        Assert.Equal("42", viewModel.MaximumRecordingSeconds);
        Assert.Equal("0.004", viewModel.SilenceRmsThreshold);
        Assert.Equal("7", viewModel.TypingDelayMs);
        Assert.False(viewModel.HasNumericErrors);
    }

    [Theory]
    [InlineData("not a number")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public async Task SaveCommand_WhenSilenceThresholdIsNotANumber_FlagsTheFieldAndSavesNothing(string value)
    {
        var settings = TestSettings.Create(new InMemoryFileStore(), new AppSettings { SilenceRmsThreshold = 0.004f });
        var viewModel = Create(settings);
        await viewModel.InitializeAsync();

        viewModel.SilenceRmsThreshold = value;
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Silence threshold must be a number between 0.0001 and 0.1.", viewModel.SilenceRmsThresholdError);
        Assert.Equal("Fix the highlighted fields before saving.", viewModel.SaveError);
        Assert.Equal(0.004f, settings.Current.SilenceRmsThreshold);
    }

    [Fact]
    public async Task SaveCommand_WhenNumericFieldsAreOutOfRange_FlagsEachOneAndSavesNothing()
    {
        var settings = TestSettings.Create(new InMemoryFileStore());
        var viewModel = Create(settings);
        await viewModel.InitializeAsync();

        viewModel.HistoryItemsToKeep = "99999";
        viewModel.MaximumRecordingSeconds = "0";
        viewModel.SilenceRmsThreshold = "5";
        viewModel.TypingDelayMs = "-3";

        Assert.Equal("History items to keep must be between 0 and 5000.", viewModel.HistoryItemsToKeepError);
        Assert.Equal("Max recording seconds must be between 1 and 3600.", viewModel.MaximumRecordingSecondsError);
        Assert.Equal("Silence threshold must be between 0.0001 and 0.1.", viewModel.SilenceRmsThresholdError);
        Assert.Equal("Typing delay must be between 0 and 100.", viewModel.TypingDelayMsError);

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(50, settings.Current.HistoryItemsToKeep);
        Assert.Equal(120, settings.Current.MaximumRecordingSeconds);
        Assert.Equal(0.003f, settings.Current.SilenceRmsThreshold);
        Assert.Equal(2, settings.Current.TypingDelayMs);
    }

    [Fact]
    public async Task SaveCommand_WhenNumericFieldIsBlank_FlagsOnlyThatField()
    {
        var settings = TestSettings.Create(new InMemoryFileStore());
        var viewModel = Create(settings);
        await viewModel.InitializeAsync();

        viewModel.MaximumRecordingSeconds = string.Empty;

        Assert.Equal("Enter a whole number between 1 and 3600.", viewModel.MaximumRecordingSecondsError);
        Assert.Null(viewModel.SilenceRmsThresholdError);
        Assert.True(viewModel.HasNumericErrors);

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal(120, settings.Current.MaximumRecordingSeconds);
    }

    [Fact]
    public async Task SaveCommand_WhenARejectedFieldIsCorrected_ClearsTheFlagAndPersists()
    {
        var settings = TestSettings.Create(new InMemoryFileStore());
        var viewModel = Create(settings);
        await viewModel.InitializeAsync();

        viewModel.SilenceRmsThreshold = "0.000";
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Silence threshold must be between 0.0001 and 0.1.", viewModel.SilenceRmsThresholdError);

        viewModel.SilenceRmsThreshold = "0.0005";

        Assert.Null(viewModel.SilenceRmsThresholdError);
        Assert.False(viewModel.HasNumericErrors);

        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Null(viewModel.SaveError);
        Assert.Equal(0.0005f, settings.Current.SilenceRmsThreshold);

        settings.Reload();

        Assert.Equal(0.0005f, settings.Current.SilenceRmsThreshold);
    }
}
