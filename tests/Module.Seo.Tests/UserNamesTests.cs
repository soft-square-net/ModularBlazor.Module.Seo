using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions.Users;
using Core = soft.square.net.WebApi.Modules.Seo.Core.PolicyAggregate;

namespace soft.square.net.Module.Seo.Tests;

/// <summary>Who saved a version, by name (the host's IUserNameService), never by raw id.</summary>
public class UserNamesTests
{
    private sealed class Page : SeoPageBase
    {
        public Page(IUserNameService names, string me)
        {
            var texts = Substitute.For<IStringLocalizerFactory>();
            var l = Substitute.For<IStringLocalizer>();
            l[Arg.Any<string>()].Returns(c => new LocalizedString((string)c[0], (string)c[0]));
            l[Arg.Any<string>(), Arg.Any<object[]>()].Returns(c =>
                new LocalizedString((string)c[0], string.Format((string)c[0], (object[])c[1])));
            texts.Create(Arg.Any<Type>()).Returns(l);
            TextFactory = texts;
            UserNames = names;
            var auth = Substitute.For<AuthenticationStateProvider>();
            auth.GetAuthenticationStateAsync().Returns(new AuthenticationState(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", me)], "test"))));
            Auth = auth;
        }

        public Task Load(params string?[] ids) => LoadNamesAsync(ids);
        public string Label(string? id) => Who(id);
    }

    private static IUserNameService Names(Dictionary<string, string> known, List<string[]> calls)
    {
        var names = Substitute.For<IUserNameService>();
        names.ResolveAsync(Arg.Any<IEnumerable<string?>>(), Arg.Any<CancellationToken>()).Returns(c =>
        {
            var asked = ((IEnumerable<string?>)c[0]).OfType<string>().ToArray();
            calls.Add(asked);
            return (IReadOnlyDictionary<string, string>)asked.Where(known.ContainsKey).ToDictionary(id => id, id => known[id]);
        });
        return names;
    }

    [Fact]
    public async Task Savers_show_by_name_the_signed_in_user_as_you_and_the_seed_as_the_module()
    {
        var calls = new List<string[]>();
        var page = new Page(Names(new() { ["u-1"] = "Mona Ali", ["me"] = "Sami" }, calls), me: "me");

        await page.Load("u-1", "me", "u-1", SeoPageBase.StarterActor, "516ef895-38a6-49b8", null);

        page.Label("u-1").ShouldBe("Mona Ali");
        page.Label("me").ShouldBe("Sami (you)");
        page.Label(SeoPageBase.StarterActor).ShouldBe("the SEO module");
        page.Label("516ef895-38a6-49b8").ShouldBe("unknown user (⁦516ef895…⁩)");
        page.Label(null).ShouldBe("");
        calls.ShouldHaveSingleItem().ShouldBe(["u-1", "me", "516ef895-38a6-49b8"]); // one call, no duplicates, not the seed
    }

    [Fact]
    public async Task Names_already_known_are_not_asked_again()
    {
        var calls = new List<string[]>();
        var page = new Page(Names(new() { ["u-1"] = "Mona Ali" }, calls), me: "me");

        await page.Load("u-1");
        await page.Load("u-1", SeoPageBase.StarterActor);

        calls.Count.ShouldBe(1);
    }

    [Fact]
    public void The_client_knows_the_seeds_actor() => SeoPageBase.StarterActor.ShouldBe(Core.SeoPolicy.StarterActor);
}
