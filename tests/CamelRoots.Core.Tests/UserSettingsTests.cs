using System.IO;
using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class UserSettingsTests
    {
        [Fact]
        public void RoundTripsAndKeepsUnknownKeys()
        {
            var s = UserSettings.Parse("; c\r\ntheme = dark\r\nfuture=thing\r\nbad line\r\n");
            Assert.Equal(ThemeChoice.Dark, s.Theme);
            s.Theme = ThemeChoice.Light;
            s.Language = "it";
            var back = UserSettings.Parse(s.Write());
            Assert.Equal(ThemeChoice.Light, back.Theme);
            Assert.Equal("it", back.Language);
            Assert.Equal("thing", back.Get("future"));
        }

        [Theory]
        [InlineData(ThemeChoice.MatchRevit, null, false)]
        [InlineData(ThemeChoice.MatchRevit, true, true)]
        [InlineData(ThemeChoice.MatchRevit, false, false)]
        [InlineData(ThemeChoice.Dark, false, true)]
        [InlineData(ThemeChoice.Light, true, false)]
        public void ResolvesTheme(ThemeChoice c, bool? host, bool dark) => Assert.Equal(dark, UserSettings.IsDark(c, host));

        [Fact]
        public void DefaultsToMatchRevit() => Assert.Equal(ThemeChoice.MatchRevit, UserSettings.Parse("").Theme);

        [Fact]
        public void SavesAndLoads()
        {
            var p = Path.Combine(Path.GetTempPath(), "cr-settings-" + System.Guid.NewGuid().ToString("N"), "settings.ini");
            var s = new UserSettings { Theme = ThemeChoice.Dark };
            Assert.True(s.Save(p));
            Assert.Equal(ThemeChoice.Dark, UserSettings.Load(p).Theme);
            Assert.Equal(ThemeChoice.MatchRevit, UserSettings.Load(p + ".missing").Theme);
        }
    }
}
