using System.Text.Json;
using System.Text.Json.Nodes;

namespace HawkSearch.Sdk.Internal
{
    /// <summary>Builds request bodies without changing the caller's request object.</summary>
    internal static class Body
    {
        /// <summary>The request as JSON, with ClientGuid and the visitor's ids added (the caller's own values win).</summary>
        public static JsonObject WithClient(object request, string clientGuid, HawkSearchVisitor? visitor, string clientDataKey = "ClientData", string? visitorKey = null)
        {
            var node = JsonSerializer.SerializeToNode(request, request.GetType(), Transport.Json) as JsonObject ?? new JsonObject();
            node["ClientGuid"] = clientGuid;
            if (visitor?.VisitorId != null || visitor?.VisitId != null)
            {
                if (visitorKey != null)
                {
                    // flat body (recommendations: visitorId / visitId at the top)
                    if (visitor!.VisitorId != null && node["visitorId"] == null) node["visitorId"] = visitor.VisitorId.Value.ToString();
                    if (visitor.VisitId != null && node["visitId"] == null) node["visitId"] = visitor.VisitId.Value.ToString();
                }
                else
                {
                    if (node[clientDataKey] is not JsonObject cd) node[clientDataKey] = cd = new JsonObject();
                    if (visitor!.VisitorId != null && cd["VisitorId"] == null) cd["VisitorId"] = visitor.VisitorId.Value.ToString();
                    if (visitor.VisitId != null && cd["VisitId"] == null) cd["VisitId"] = visitor.VisitId.Value.ToString();
                }
            }
            return node;
        }
    }
}
