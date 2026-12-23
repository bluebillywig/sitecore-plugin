using System;
using System.Globalization;
using System.Web;
using BlueBillywig.Sitecore.Configuration;
using BlueBillywig.Sitecore.Core.Embedding;
using Newtonsoft.Json;
using Sitecore;

namespace BlueBillywig.Sitecore.Dialogs
{
    /// <summary>
    /// What picker.js asks for: lists, playouts and thumbnails. Read-only, and only for people who can use the Sitecore client. The API
    /// key stays on the server.
    /// </summary>
    public class PickerHandler : IHttpHandler
    {
        public bool IsReusable => true;

        public void ProcessRequest(HttpContext context)
        {
            var response = context.Response;
            response.TrySkipIisCustomErrors = true;
            response.Headers["X-Content-Type-Options"] = "nosniff";
            if (!IsEditor())
            {
                Json(response, 403, new { error = "Sign in to Sitecore again." });
                return;
            }

            if (context.Request.HttpMethod != "GET")
            {
                Json(response, 405, new { error = "Method not allowed." });
                return;
            }

            var query = context.Request.QueryString;
            switch (query["action"])
            {
                case "search":
                    if (!Enum.TryParse(query["type"], true, out VideoType type) || !Enum.IsDefined(typeof(VideoType), type))
                    {
                        break;
                    }

                    int.TryParse(query["page"], NumberStyles.None, CultureInfo.InvariantCulture, out var page);
                    var result = BlueBillywigContext.Library.Search(type, query["q"], query["media"], page);
                    Json(response, result.Error == null ? 200 : 502, result);
                    return;
                case "playouts":
                    Json(response, 200, BlueBillywigContext.Library.GetPlayouts());
                    return;
                case "thumbnail":
                    if (!long.TryParse(query["id"], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || !VideoValue.IsValidId(id))
                    {
                        break;
                    }

                    var image = BlueBillywigContext.Library.GetThumbnail(id);
                    if (image == null)
                    {
                        response.Cache.SetCacheability(HttpCacheability.NoCache);
                        response.StatusCode = 404;
                        return;
                    }

                    // The editor's own browser may keep it: paging back and forth asks for the same images again.
                    response.Cache.SetCacheability(HttpCacheability.Private);
                    response.Cache.SetMaxAge(TimeSpan.FromMinutes(5));
                    response.ContentType = image.ContentType;
                    response.BinaryWrite(image.Content);
                    return;
            }

            Json(response, 400, new { error = "Invalid request." });
        }

        private static bool IsEditor()
        {
            var user = Context.User;
            return user != null && user.IsAuthenticated && (user.IsAdministrator || user.IsInRole("sitecore\\Sitecore Client Users"));
        }

        private static void Json(HttpResponse response, int status, object value)
        {
            response.Cache.SetCacheability(HttpCacheability.NoCache);
            response.Cache.SetNoStore();
            response.StatusCode = status;
            response.ContentType = "application/json";
            response.Write(JsonConvert.SerializeObject(value));
        }
    }
}
