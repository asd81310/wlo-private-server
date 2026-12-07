namespace Game.Bots
{
	public abstract class GmBot : Character
	{
		public override byte Level
		{
			get
			{
				return 220;
			}
		}

		public GmBot()
		{
			CharID = 100u;
			base.Body = BodyStyle.none;
			base.Element = Affinity.Earth;
			base.LoginMap = 10019;
			base.CurX = 722;
			base.CurY = 995;
			base.Head = 0;
			base.HairColor = 44828;
			base.SkinColor = 6781;
			base.ClothingColor = 44828;
			base.EyeColor = 6781;
			base.Job = RebornJob.none;
			base.NickName = "";
		}
	}
}
