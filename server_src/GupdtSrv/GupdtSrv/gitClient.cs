using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Octokit;

namespace GupdtSrv
{
	public class gitClient
	{
		public event EventHandler GitinfoUpdated;

		public event EventHandler<Exception> onError;

		public event EventHandler<string> infopipe;

		public event GitUpdate onNewUpdate;

		public async Task<bool> CheckFor_Update(string Repo, string Branch, Version myVer)
		{
			if (Branch == "")
			{
				if (this.onError != null)
				{
					this.onError(this, new Exception("Branch has not been setuped"));
				}
				return false;
			}
			if (this.infopipe != null)
			{
				this.infopipe(this, "Checking for Update in " + Branch + " Branch");
			}
			GitHubClient client = new GitHubClient(new ProductHeaderValue("Wonderland-Private-Server"))
			{
				Credentials = new Credentials("84570ef4d208a80cc93a1095e3b63a95f45d04f2")
			};
			List<Release> ReleaseList = new List<Release>();
			Release LatestRelease = new Release();
			try
			{
				Dictionary<string, List<Release>> latest_release = (from release in await client.Release.GetAll("rcharnel", Repo)
					group release by release.TargetCommitish into g
					select (g)).ToDictionary((IGrouping<string, Release> g) => g.Key, (IGrouping<string, Release> g) => g.ToList());
				for (int a = 0; a < 6 && latest_release[Branch].Count > a; a++)
				{
					ReleaseList.Add(latest_release[Branch][a]);
				}
				if (this.GitinfoUpdated != null)
				{
					this.GitinfoUpdated(this, null);
				}
				for (int cnt = 0; cnt < 6; cnt++)
				{
					if (!(myVer != new Version(latest_release[Branch][cnt].TagName)) || !(myVer < new Version(latest_release[Branch][cnt].TagName)) || latest_release[Branch][cnt].Prerelease)
					{
						continue;
					}
					if (this.infopipe != null)
					{
						if (this.infopipe != null)
						{
							this.infopipe(this, "New Update Found on github");
						}
						if (this.infopipe != null)
						{
							this.infopipe(this, "Update- " + latest_release[Branch][cnt].TagName + " Found");
						}
						if (this.infopipe != null)
						{
							this.infopipe(this, latest_release[Branch][cnt].PublishedAt.ToString());
						}
					}
					LatestRelease = latest_release[Branch][cnt];
					if (this.onNewUpdate != null)
					{
						this.onNewUpdate(Repo, LatestRelease, ReleaseList);
					}
					return true;
				}
			}
			catch (Exception e)
			{
				if (this.onError != null)
				{
					this.onError(this, e);
				}
			}
			if (this.onNewUpdate != null)
			{
				this.onNewUpdate(Repo, LatestRelease, ReleaseList);
			}
			return false;
		}
	}
}
