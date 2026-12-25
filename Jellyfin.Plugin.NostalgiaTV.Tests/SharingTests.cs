using System.Text;
using Jellyfin.Plugin.NostalgiaTV.Configuration;
using Jellyfin.Plugin.NostalgiaTV.Scheduling;
using Jellyfin.Plugin.NostalgiaTV.Sharing;
using Jellyfin.Plugin.NostalgiaTV.Web;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.NostalgiaTV.Tests;

public class SharingTests
{
    private static readonly DateTime Monday = new(2026, 1, 5, 0, 0, 0);

    [Fact]
    public void A_shared_week_lands_on_the_same_weekday_and_hour_of_any_later_week()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(-6), null, null);
        var plan = new SharedSchedule
        {
            Programs = [.. Enumerable.Range(0, 7 * 24).Select(hour => new SharedProgram(Monday.AddHours(hour), Monday.AddHours(hour + 1), ProgramKind.Episode, 0, 1, hour))]
        };
        var now = new DateTime(2026, 3, 19, 15, 30, 0, DateTimeKind.Utc);

        plan.Place(now, zone);

        Assert.All(plan.Programs, program => Assert.InRange(program.End, now, now.AddDays(7).AddHours(1)));
        Assert.True(plan.Programs.Zip(plan.Programs.Skip(1)).All(pair => pair.First.End == pair.Second.Start));
        Assert.All(plan.Programs, program =>
        {
            var local = program.Start.AddHours(-6);
            var original = Monday.AddHours(program.Episode!.Value);
            Assert.Equal((original.DayOfWeek, original.Hour), (local.DayOfWeek, local.Hour));
        });
    }

    [Fact]
    public void Planned_programs_air_on_time_and_the_rest_is_filled()
    {
        var start = new DateTime(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);
        var catalog = Enumerable.Range(0, 30).Select(_ => new CatalogItem(Guid.NewGuid(), Guid.NewGuid(), ProgramKind.Episode, TimeSpan.FromMinutes(22))).ToList();
        var selector = new ProgramSelector(catalog, [], new SelectorRules(new Quota(0), new Quota(0)), TimeZoneInfo.Utc, new Random(1));
        PlannedItem At(int item, int slot) => new(catalog[item], start.AddMinutes(22 * slot), start.AddMinutes(22 * (slot + 1)));
        var follower = new PlanFollower(selector, [At(0, 0), At(1, 1), At(2, 4)]); // Slots 2 and 3 are missing here.

        var cursor = follower.Join(start.AddMinutes(10));
        Assert.Equal(start, cursor);
        var aired = new List<ScheduledProgram>();
        while (aired.Count < 12)
        {
            aired.Add(follower.Next(cursor));
            cursor = aired[^1].EndUtc;
        }

        Assert.Equal([catalog[0].Id, catalog[1].Id], aired.Take(2).Select(program => program.ItemId));
        Assert.Equal((catalog[2].Id, start.AddMinutes(88)), (aired[4].ItemId, aired[4].StartUtc));
        Assert.Equal(12, aired.Select(program => program.ItemId).Distinct().Count());
    }

    [Fact]
    public void Announcements_never_delay_the_shared_programming()
    {
        var start = new DateTime(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc);
        var card = TimeSpan.FromSeconds(8);
        var catalog = Enumerable.Range(0, 3).Select(_ => new CatalogItem(Guid.NewGuid(), Guid.NewGuid(), ProgramKind.Episode, TimeSpan.FromMinutes(22))).ToList();
        List<ScheduledProgram> Follow(TimeSpan slot)
        {
            var selector = new ProgramSelector(catalog, [], new SelectorRules(new Quota(0), new Quota(0), Card: card), TimeZoneInfo.Utc, new Random(1));
            var follower = new PlanFollower(selector, catalog.Select((item, index) => new PlannedItem(item, start + (slot * index), start + (slot * (index + 1)))));
            var aired = new List<ScheduledProgram>();
            for (var cursor = start; aired.Count < 4; cursor = aired[^1].EndUtc)
            {
                aired.Add(follower.Next(cursor));
            }

            return aired;
        }

        var without = Follow(TimeSpan.FromMinutes(22));
        Assert.Equal([TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, card], without.Select(program => program.Card));
        Assert.Equal(start.AddMinutes(44), without[2].StartUtc);

        var with = Follow(TimeSpan.FromMinutes(22) + card);
        Assert.All(with, program => Assert.Equal((card, TimeSpan.FromMinutes(22)), (program.Card, program.CardUtc - program.StartUtc)));
    }

    [Fact]
    public void Only_the_program_at_the_seam_of_the_week_is_cut()
    {
        // 458 programs of 22 minutes end 4 minutes before the week does; 459, 18 minutes after.
        var plan = new SharedSchedule
        {
            Programs = [.. Enumerable.Range(0, 459).Select(slot => new SharedProgram(Monday.AddMinutes(22 * slot), Monday.AddMinutes(22 * (slot + 1)), ProgramKind.Episode, 0, 1, slot))]
        };

        plan.Place(DateTime.SpecifyKind(Monday.AddDays(10).AddHours(5), DateTimeKind.Utc), TimeZoneInfo.Utc);

        var cut = Assert.Single(plan.Programs, program => program.Cut);
        Assert.Equal((458, TimeSpan.FromMinutes(4)), (cut.Episode, cut.End - cut.Start));
        Assert.True(plan.Programs.Zip(plan.Programs.Skip(1)).All(pair => pair.First.End == pair.Second.Start));
    }

    [Fact]
    public void A_package_cannot_point_outside_the_channel()
    {
        var channel = new SharedChannel
        {
            Series = [new SeriesSource { Name = "A" }],
            Schedule =
            [
                new(Monday, Monday.AddHours(1), ProgramKind.Episode, 0, 1, 1),
                new(Monday, Monday.AddHours(1), ProgramKind.Episode, 1, 1, 1),
                new(Monday, Monday.AddHours(1), ProgramKind.Movie, 0, null, null),
                new(Monday, Monday.AddHours(-1), ProgramKind.Episode, 0, 1, 1),
                new(Monday.AddDays(8), Monday.AddDays(8).AddHours(1), ProgramKind.Episode, 0, 1, 1)
            ]
        };

        Assert.Single(ChannelPackager.Validate(channel));
    }

    [Fact]
    public void Logos_travel_inside_the_package_only_if_they_are_images()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4];
            var image = Path.Combine(folder, "logo.png");
            var text = Path.Combine(folder, "secret.png");
            File.WriteAllBytes(image, png);
            File.WriteAllText(text, "secret");

            var portable = ChannelLogo.ToPortable(image);
            Assert.Equal(png, File.ReadAllBytes(ChannelLogo.ToFile(portable, folder)!));
            Assert.Empty(ChannelLogo.ToPortable(text));
            Assert.Empty(ChannelLogo.ToPortable("data:image/png;base64," + Convert.ToBase64String("<svg/>"u8)));
            Assert.Empty(ChannelLogo.ToPortable("data:image/png;base64,%%%"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_settings_page_has_nothing_that_Jellyfin_would_replace()
    {
        using var page = new StreamReader(typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.NostalgiaTV.Configuration.configPage.html")!);

        Assert.DoesNotContain("${", page.ReadToEnd(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/web/", true)]
    [InlineData("/jellyfin/web/index.html", true)]
    [InlineData("/web/main.js", false)]
    public async Task The_web_client_gets_the_script(string path, bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = path;
        var sent = new MemoryStream();
        context.Response.Body = sent;

        await WebClientExtension.AddScript(context, async inner =>
        {
            inner.Response.ContentType = "text/html";
            await inner.Response.WriteAsync("<html><body>ñ</body></html>");
        });

        var html = Encoding.UTF8.GetString(sent.ToArray());
        Assert.Equal(expected, html.Contains(WebClientExtension.Script + "</body>", StringComparison.Ordinal));
        Assert.Contains("ñ", html, StringComparison.Ordinal);
    }
}
