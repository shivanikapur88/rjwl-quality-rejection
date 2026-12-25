// Recovered by decompiling the supplied Quality.Mobile.Core.dll (Debug build, 23 Oct 2026); the original source was not in the package.
using System.Collections.Generic;
using System.Linq;

namespace Quality.Mobile.Core.ViewModels;

public static class UserRoles
{
	public static readonly IReadOnlyList<RoleOption> All = new RoleOption[5]
	{
		new RoleOption("QualityInspector", "Quality Inspector"),
		new RoleOption("Supervisor", "Supervisor"),
		new RoleOption("PlantQualityManager", "HOD (Plant Quality Manager)"),   // R128 L20: the register's two roles, as db/19 names them
		new RoleOption("Management", "Management"),
		new RoleOption("Administrator", "Administrator")
	};

	public static string Label(string role)
	{
		return All.FirstOrDefault((RoleOption r) => r.Value == role)?.Label ?? role;
	}
}
