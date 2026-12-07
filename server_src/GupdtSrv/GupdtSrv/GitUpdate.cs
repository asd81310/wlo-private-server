using System.Collections.Generic;
using Octokit;

namespace GupdtSrv
{
	public delegate void GitUpdate(string repo, Release latest, List<Release> listofupdates);
}
