using System;
using System.Collections.Specialized;
using BlueBillywig.Sitecore.Configuration;
using BlueBillywig.Sitecore.Core.Embedding;
using BlueBillywig.Sitecore.Dialogs;
using Sitecore;
using Sitecore.Diagnostics;
using Sitecore.Globalization;
using Sitecore.Shell.Framework.Commands;
using Sitecore.Web;
using Sitecore.Web.UI.Sheer;

namespace BlueBillywig.Sitecore.Commands
{
    /// <summary>
    /// The field's "Choose video" button in the Experience Editor. Uses the page's own contract for field buttons: the value comes in as
    /// scPlainValue, and goes back through scHtmlValue, scPlainValue and scSetHtmlValue. Serializable because Sheer keeps the command
    /// between opening and closing the dialog.
    /// </summary>
    [Serializable]
    public class EditVideo : Command
    {
        public override void Execute(CommandContext context)
        {
            Assert.ArgumentNotNull(context, "context");
            var parameters = new NameValueCollection(context.Parameters) { ["value"] = WebUtil.GetFormValue("scPlainValue") };
            Context.ClientPage.Start(this, "Run", parameters);
        }

        protected virtual void Run(ClientPipelineArgs args)
        {
            Assert.ArgumentNotNull(args, "args");
            if (!args.IsPostBack)
            {
                VideoPicker.Show(args.Parameters["value"]);
                args.WaitForPostBack();
                return;
            }

            var video = args.HasResult ? VideoValue.Parse(args.Result) : null;
            if (video != null)
            {
                UpdatePage(args, video);
            }
        }

        protected static void UpdatePage(ClientPipelineArgs args, VideoValue video)
        {
            Language.TryParse(args.Parameters["language"] ?? string.Empty, out var language);
            var html = video == null
                ? "[No video chosen]"
                : BlueBillywigContext.Renderer.Render(video, BlueBillywigContext.CreateRenderContext(language?.CultureInfo, true));
            SheerResponse.SetAttribute("scHtmlValue", "value", html);
            SheerResponse.SetAttribute("scPlainValue", "value", video?.ToJson() ?? string.Empty);
            // The last argument says that an empty value is meant; without it the page would save the HTML.
            SheerResponse.Eval("scSetHtmlValue(" + StringUtil.EscapeJavascriptString(args.Parameters["controlid"] ?? string.Empty) + ", false, " + (video == null ? "true" : "false") + ")");
        }
    }

    /// <summary>The field's "Clear" button in the Experience Editor.</summary>
    [Serializable]
    public class ClearVideo : EditVideo
    {
        protected override void Run(ClientPipelineArgs args)
        {
            Assert.ArgumentNotNull(args, "args");
            UpdatePage(args, null);
        }
    }
}
