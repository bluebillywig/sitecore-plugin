using System.Web;
using System.Web.UI;
using BlueBillywig.Sitecore.Configuration;
using BlueBillywig.Sitecore.Core.Embedding;
using BlueBillywig.Sitecore.Core.Library;
using BlueBillywig.Sitecore.Dialogs;
using Sitecore.Diagnostics;
using Sitecore.Shell.Applications.ContentEditor;
using Sitecore.Web.UI.Sheer;
using SitecoreContext = Sitecore.Context;

namespace BlueBillywig.Sitecore.Fields
{
    /// <summary>
    /// The field in the Content Editor: a hidden input with the stored JSON and a card that says which video it is. "Choose video" and
    /// "Clear" are menu items of the field type in the core database; they arrive here as messages.
    /// </summary>
    public class Video : Text
    {
        protected override void DoRender(HtmlTextWriter output)
        {
            Assert.ArgumentNotNull(output, "output");
            // The name and id must be this.ID: that is where the Content Editor looks for the value.
            output.Write("<input type=\"hidden\" id=\"{0}\" name=\"{0}\" value=\"{1}\" />", this.ID, HttpUtility.HtmlAttributeEncode(this.Value ?? string.Empty));
            output.Write("<div id=\"{0}_card\">{1}</div>", this.ID, RenderCard(this.Value));
        }

        public override void HandleMessage(Message message)
        {
            Assert.ArgumentNotNull(message, "message");
            if (message["id"] == this.ID)
            {
                switch (message.Name)
                {
                    case "bluebillywig:select":
                        if (this.CanEdit())
                        {
                            SitecoreContext.ClientPage.Start(this, "SelectVideo");
                        }

                        return;
                    case "bluebillywig:clear":
                        if (this.CanEdit())
                        {
                            this.Update(string.Empty);
                        }

                        return;
                }
            }

            base.HandleMessage(message);
        }

        /// <summary>Runs twice: once to open the picker and once when it closes.</summary>
        protected void SelectVideo(ClientPipelineArgs args)
        {
            Assert.ArgumentNotNull(args, "args");
            if (!args.IsPostBack)
            {
                VideoPicker.Show(this.Value);
                args.WaitForPostBack();
                return;
            }

            var video = args.HasResult ? VideoValue.Parse(args.Result) : null;
            if (video != null)
            {
                this.Update(video.ToJson());
            }
        }

        private static string RenderCard(string raw)
        {
            const string Box = "display:flex;align-items:center;gap:12px;padding:8px;border:1px solid #ccc;background:#fff;min-height:36px;";
            if (string.IsNullOrEmpty(raw))
            {
                return "<div style=\"" + Box + "color:#666\">No video chosen</div>";
            }

            var video = VideoValue.Parse(raw);
            if (video == null)
            {
                return "<div style=\"" + Box + "color:#b00\">This is not a valid Blue Billywig video. Choose a video to replace it.</div>";
            }

            LibraryItem item = BlueBillywigContext.Library.Find(video.Type, video.Id);
            var image = item != null && item.HasThumbnail
                ? "<img alt=\"\" width=\"128\" height=\"72\" style=\"object-fit:cover;background:#000\" src=\"" + BlueBillywigContext.EditorPath + "/Picker.ashx?action=thumbnail&amp;id=" + video.Id + "\" />"
                : string.Empty;
            var details = video.Type.ToString().ToLowerInvariant() + " " + video.Id
                + (item == null ? ", details not available" : string.IsNullOrEmpty(item.Status) ? string.Empty : ", " + item.Status);
            return "<div style=\"" + Box + "\">" + image + "<div><strong>" + HttpUtility.HtmlEncode(item?.Title ?? "Blue Billywig video")
                + "</strong><br />" + HttpUtility.HtmlEncode(details) + "</div></div>";
        }

        private bool CanEdit() => !this.ReadOnly && !this.Disabled;

        private void Update(string value)
        {
            if (this.Value == value)
            {
                return;
            }

            this.Value = value;
            SitecoreContext.ClientPage.Modified = true;
            SheerResponse.SetAttribute(this.ID, "value", value);
            SheerResponse.SetInnerHtml(this.ID + "_card", RenderCard(value));
            SheerResponse.Eval("scContent.startValidators()");
        }
    }
}
