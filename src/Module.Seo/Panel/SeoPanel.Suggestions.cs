using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using soft.square.net.WebApi.Modules.Seo.Client;

namespace soft.square.net.Module.Seo.Panel;

/// <summary>
/// The panel's keyword suggestions (wave 7b; design.md, "Where the editor sees them"): the merged list for the language
/// shown, grouped by the value they fit, each with its reasons, "Add" (the concept goes into that Keyword value, saved
/// at once like the panel's other changes) and "Dismiss" (not suggested again on this post). Loaded after each check.
/// </summary>
public partial class SeoPanel
{
    private PostSuggestionsDto? _suggestions;
    private string? _suggestionsError;
    private bool _suggestionsBusy;

    /// <summary>The suggestions grouped by the Keyword value they go in (null key: the kind has none), in the kind's order.</summary>
    private IEnumerable<IGrouping<string?, SuggestionDto>> SuggestionGroups()
    {
        if (_suggestions is null) return [];
        var order = _suggestions.Values.Select(v => v.Key).ToList();
        return _suggestions.Suggestions.GroupBy(s => s.Value)
            .OrderBy(g => g.Key is null ? int.MaxValue : order.IndexOf(g.Key) is var i && i >= 0 ? i : int.MaxValue - 1);
    }

    /// <summary>A suggestion can be added here now: a concept, a value to put it in, the original language, and nothing unsaved.</summary>
    private bool CanAdd(SuggestionDto s) =>
        CanSave && _view is { IsOriginal: true } && !HostHasChanges && !_form.IsDirty && !_suggestionsBusy
        && s.ConceptId is { Length: > 0 } && s.Value is { Length: > 0 };

    private bool CanDismiss => !ReadOnly && _post is not null && (_post.CanEditValues || _post.CanTranslate) && !_suggestionsBusy;

    private string ValueLabel(string? key) =>
        key is null ? L["Keywords"] : _suggestions?.Values.FirstOrDefault(v => v.Key == key)?.Fits switch
        {
            "about" => L["About"],
            "mentions" => L["Mentions"],
            _ => key == "keywords" ? L["Keywords"] : key
        } ?? key;

    private static string ScoreText(double score) => Math.Round(score * 100).ToString(CultureInfo.InvariantCulture) + "%";

    private async Task LoadSuggestionsAsync()
    {
        var id = PostIdTrimmed;
        if (id is null || _view is null) { _suggestions = null; return; }
        _suggestionsError = null;
        try
        {
            _suggestions = await Api.GetSuggestionsAsync(id, _view.Culture);
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect();
        }
        catch (Exception ex) when (ex is SeoApiException or HttpRequestException or JsonException)
        {
            _suggestions = null;
            _suggestionsError = ex switch
            {
                SeoApiException { StatusCode: 400 } => null, // no kind or no translation: the check already says so
                SeoApiException { StatusCode: 404 } => null,
                SeoApiException { StatusCode: 503 } => L["Content or DynamicFields did not answer; try again in a moment."],
                _ => Describe(ex)
            };
        }
        StateHasChanged();
    }

    private async Task AddSuggestionAsync(SuggestionDto suggestion)
    {
        if (_post is null || !CanAdd(suggestion)) return;
        var value = _suggestions?.Values.FirstOrDefault(v => v.Key == suggestion.Value);
        _suggestionsBusy = true;
        StateHasChanged();
        try
        {
            var id = Uri.EscapeDataString(_post.Id.ToString(CultureInfo.InvariantCulture));
            using var content = JsonContent.Create(_post.AddConceptRequest(suggestion.Value!, suggestion.ConceptId!, value?.Multiple ?? true));
            using var response = await ContentHttp.PutAsync($"api/content/posts/{id}", content);
            if (!response.IsSuccessStatusCode)
            {
                await MudTail.ToastAsync(ContentError(response.StatusCode, await ProblemAsync(response), reading: false), "error");
                return;
            }
            _post = PanelPost.Parse(await response.Content.ReadAsStringAsync());
            _versionSeen = Version;
            await ShowLanguageAsync();
            await MudTail.ToastAsync(string.Format(L["{0} is added to the post."], suggestion.Name), "success");
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect();
            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            await MudTail.ToastAsync(Describe(ex), "error");
            return;
        }
        finally
        {
            _suggestionsBusy = false;
            StateHasChanged();
        }
        if (Saved.HasDelegate) await Saved.InvokeAsync(_post.Version);
        await RunCheckAsync();
    }

    private async Task DismissSuggestionAsync(SuggestionDto suggestion)
    {
        var id = PostIdTrimmed;
        if (id is null || !CanDismiss) return;
        _suggestionsBusy = true;
        StateHasChanged();
        try
        {
            await Api.DismissSuggestionAsync(id, new SuggestionDismissal { ConceptId = suggestion.ConceptId, Name = suggestion.ConceptId is null ? suggestion.Name : null });
            if (_suggestions is not null)
                _suggestions.Suggestions = [.. _suggestions.Suggestions.Where(s => s.Key != suggestion.Key)];
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect();
        }
        catch (Exception ex) when (ex is SeoApiException or HttpRequestException or JsonException)
        {
            await MudTail.ToastAsync(ex is SeoApiException { StatusCode: 403 } ? L["You may not change this post now."] : Describe(ex), "error");
        }
        finally
        {
            _suggestionsBusy = false;
            StateHasChanged();
        }
    }
}
