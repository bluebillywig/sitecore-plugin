using System;
using BlueBillywig.Sitecore.Configuration;
using BlueBillywig.Sitecore.Core.Embedding;
using Sitecore;
using Sitecore.Diagnostics;
using Sitecore.Pipelines.RenderField;

namespace BlueBillywig.Sitecore.Pipelines
{
    /// <summary>
    /// Turns a "Blue Billywig Video" field into the player wherever the field is rendered: Razor, SXA rendering variants, web forms, XSLT.
    /// Without it the page would show the stored JSON. Runs before RenderWebEditing, which reads the flag that turns off inline typing.
    /// </summary>
    public class RenderVideoField
    {
        public virtual void Process(RenderFieldArgs args)
        {
            Assert.ArgumentNotNull(args, "args");
            if (!BlueBillywigContext.FieldTypeKey.Equals(args.FieldTypeKey, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            args.DisableWebEditContentEditing = true;
            var raw = args.Result.FirstPart;
            args.Result.FirstPart = string.Empty;
            args.Result.LastPart = string.Empty;

            try
            {
                args.Result.FirstPart = BlueBillywigContext.Renderer.Render(
                    VideoValue.Parse(raw),
                    BlueBillywigContext.CreateRenderContext(args.Item?.Language?.CultureInfo, Context.PageMode.IsExperienceEditor));
            }
            catch (Exception exception)
            {
                // One broken video must not take the page down.
                Log.Error("Blue Billywig: could not render field " + args.FieldName + " of " + args.Item?.ID, exception, this);
            }
        }
    }
}
