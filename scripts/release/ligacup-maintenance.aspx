<%@ Page Language="C#" ResponseEncoding="utf-8" EnableViewState="false" EnableSessionState="false" %>
<script runat="server">
protected void Page_Load(object sender, EventArgs e)
{
    Response.Cache.SetCacheability(HttpCacheability.NoCache);
    Response.Cache.SetNoStore();
    Response.TrySkipIisCustomErrors = true;
    Response.StatusCode = 503;
    Response.AddHeader("Retry-After", "30");
    Response.AddHeader("X-LigaCup-Maintenance", "planned");
}
</script>
