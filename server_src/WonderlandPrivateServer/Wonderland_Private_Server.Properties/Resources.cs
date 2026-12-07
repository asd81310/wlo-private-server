using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Wonderland_Private_Server.Properties
{
	[GeneratedCode("System.Resources.Tools.StronglyTypedResourceBuilder", "4.0.0.0")]
	[DebuggerNonUserCode]
	[CompilerGenerated]
	internal class Resources
	{
		private static ResourceManager resourceMan;

		private static CultureInfo resourceCulture;

		[EditorBrowsable(EditorBrowsableState.Advanced)]
		internal static ResourceManager ResourceManager
		{
			get
			{
				if (object.ReferenceEquals(resourceMan, null))
				{
					ResourceManager resourceManager = new ResourceManager("Wonderland_Private_Server.Properties.Resources", typeof(Resources).Assembly);
					resourceMan = resourceManager;
				}
				return resourceMan;
			}
		}

		[EditorBrowsable(EditorBrowsableState.Advanced)]
		internal static CultureInfo Culture
		{
			get
			{
				return resourceCulture;
			}
			set
			{
				resourceCulture = value;
			}
		}

		internal static Bitmap _1383936576_refresh
		{
			get
			{
				object @object = ResourceManager.GetObject("_1383936576_refresh", resourceCulture);
				return (Bitmap)@object;
			}
		}

		internal static Bitmap bullet_green
		{
			get
			{
				object @object = ResourceManager.GetObject("bullet_green", resourceCulture);
				return (Bitmap)@object;
			}
		}

		internal static Bitmap bullet_red
		{
			get
			{
				object @object = ResourceManager.GetObject("bullet_red", resourceCulture);
				return (Bitmap)@object;
			}
		}

		internal static Bitmap checkmark_24_48
		{
			get
			{
				object @object = ResourceManager.GetObject("checkmark_24_48", resourceCulture);
				return (Bitmap)@object;
			}
		}

		internal static Bitmap install_button
		{
			get
			{
				object @object = ResourceManager.GetObject("install_button", resourceCulture);
				return (Bitmap)@object;
			}
		}

		internal Resources()
		{
		}
	}
}
