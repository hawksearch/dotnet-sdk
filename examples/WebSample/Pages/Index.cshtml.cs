using HawkSearch.Sdk;
using HawkSearch.Sdk.Recommendations;
using HawkSearch.Sdk.Tracking;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace WebSample.Pages;

public class IndexModel(HawkSearchClient hs, VisitorContext vc, IConfiguration config, ILogger<IndexModel> log) : PageModel
{
    public RecommendationsBlock Recommendations { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        try
        {
            var widgetGuid = Guid.Parse(config["Sample:RecommendationWidget"]!);
            var r = await hs.Recommendations.GetWidgetItemsAsync(new[] { widgetGuid }, visitor: vc.Visitor, cancellationToken: ct);
            Recommendations = new RecommendationsBlock { Widget = r.WidgetItems.FirstOrDefault(), RequestId = r.RequestId };
        }
        catch (HawkSearchException e)
        {
            log.LogWarning(e, "Recommendations failed"); // the page still works without them
        }

        try { await hs.Tracking.PageLoadAsync(vc.Visitor, PageType.Other, page: vc.Page, cancellationToken: ct); }
        catch (Exception e) { log.LogWarning(e, "HawkSearch tracking failed"); }
    }
}

public class RecommendationsBlock
{
    public RecommendationWidget? Widget { get; init; }
    public string? RequestId { get; init; }
}
