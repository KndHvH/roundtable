using Mesa.Core;
namespace Mesa.Tests;

public class UpdateTests
{
    const string Good = "https://github.com/KndHvH/roundtable/releases/download/v1.1/Roundtable-Setup-1.1.exe";
    static string Release(string tag = "v1.1", string name = "Roundtable-Setup-1.1.exe", string url = Good, string digest = "\"sha256:ABC\"", string draft = "false", string pre = "false") =>
        $$"""{"tag_name":"{{tag}}","draft":{{draft}},"prerelease":{{pre}},"assets":[{"name":"notes.txt"},{"name":"{{name}}","size":12,"digest":{{digest}},"browser_download_url":"{{url}}"}]}""";
    static Update? Read(string json) => Update.Newer(json, new(1, 0, 0, 0));

    [Fact] public void Newer_release_is_found() => Assert.Equal(new Update(new(1, 1), Good, "abc", 12), Read(Release()));
    [Fact] public void Ten_is_newer_than_nine() => Assert.NotNull(Update.Newer(Release("v1.10", "Roundtable-Setup-1.10.exe"), new(1, 9, 0)));
    [Theory] [InlineData("v1.0")] [InlineData("v0.9")] [InlineData("nightly")] public void Same_older_or_unreadable_is_not(string tag) => Assert.Null(Read(Release(tag, $"Roundtable-Setup-{tag.TrimStart('v')}.exe")));
    [Fact] public void Installed_version_is_not_offered_again() => Assert.Null(Update.Newer(Release(), new(1, 1, 0, 0)));
    [Fact] public void Drafts_and_previews_are_not() { Assert.Null(Read(Release(draft: "true"))); Assert.Null(Read(Release(pre: "true"))); }
    [Fact] public void Without_the_installer_or_its_sum_it_is_not() { Assert.Null(Read(Release(name: "other.exe"))); Assert.Null(Read(Release(digest: "null"))); }
    [Fact] public void Another_site_is_not() => Assert.Null(Read(Release(url: "https://example.com/Roundtable-Setup-1.1.exe")));
    [Theory] [InlineData("")] [InlineData("[]")] [InlineData("{}")] [InlineData("<html>")] [InlineData("""{"message":"Not Found"}""")] public void Strange_answers_are_not(string json) => Assert.Null(Read(json));
}
