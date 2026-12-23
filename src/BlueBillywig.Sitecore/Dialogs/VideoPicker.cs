using System;
using BlueBillywig.Sitecore.Core.Embedding;
using Sitecore;
using Sitecore.Diagnostics;
using Sitecore.Text;
using Sitecore.Web;
using Sitecore.Web.UI.HtmlControls;
using Sitecore.Web.UI.Pages;
using Sitecore.Web.UI.Sheer;

namespace BlueBillywig.Sitecore.Dialogs
{
    /// <summary>
    /// Code-beside of Picker.xml. The browsing happens in picker.js, which keeps the choice in <see cref="VideoValueBox"/>; here it is
    /// checked again before it goes back to the field.
    /// </summary>
    public class VideoPicker : DialogForm
    {
        // Sheer fills this from the control with the same ID in Picker.xml.
        protected Edit VideoValueBox;

        /// <summary>Opens the picker. The caller waits for the postback and finds the chosen JSON in the pipeline's result.</summary>
        public static void Show(string value)
        {
            var url = new UrlString(UIUtil.GetUri("control:BlueBillywig.VideoPicker"));
            var handle = new UrlHandle();
            handle["value"] = value ?? string.Empty;
            handle.Add(url);
            SheerResponse.ShowModalDialog(url.ToString(), "1000", "700", string.Empty, true);
        }

        protected override void OnLoad(EventArgs e)
        {
            Assert.ArgumentNotNull(e, "e");
            base.OnLoad(e);
            if (!Context.ClientPage.IsEvent)
            {
                this.VideoValueBox.Value = VideoValue.Parse(UrlHandle.Get()["value"])?.ToJson() ?? string.Empty;
            }
        }

        protected override void OnOK(object sender, EventArgs args)
        {
            Assert.ArgumentNotNull(sender, "sender");
            Assert.ArgumentNotNull(args, "args");
            var video = VideoValue.Parse(this.VideoValueBox.Value);
            if (video == null)
            {
                SheerResponse.Alert("Choose a video first, or press Cancel.");
                return;
            }

            SheerResponse.SetDialogValue(video.ToJson());
            base.OnOK(sender, args);
        }
    }
}
