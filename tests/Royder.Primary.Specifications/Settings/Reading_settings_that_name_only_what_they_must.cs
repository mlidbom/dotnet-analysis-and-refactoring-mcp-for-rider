using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Settings;

public class Reading_settings_that_name_only_what_they_must : ASettingsFile
{
   readonly PrimarySettings _settings;

   public Reading_settings_that_name_only_what_they_must() => _settings = Read();

   [XF] public void the_primary_serves_port_23751() => _settings.Port.Must().Be(23751);

   [XF] public void it_knows_of_no_desktop_Rider_s_port() => _settings.DesktopPort.Must().BeNull();

   [XF] public void it_trusts_no_folder_of_repositories() => _settings.RepositoryFolders.Must().BeEmpty();

   [XF] public void an_unused_managed_project_closes_after_30_minutes() => _settings.IdleSeconds.Must().Be(30 * 60);

   [XF] public void the_private_Rider_serves_at_most_nine_worktrees() => _settings.MaxPrivateWorktrees.Must().Be(9);

   [XF] public void a_tool_call_is_answered_within_55_seconds() => _settings.AnswerWithinSeconds.Must().Be(55);

   [XF] public void the_private_Rider_s_heap_is_2048_MiB() => _settings.Rider.HeapMiB.Must().Be(2048);

   [XF] public void the_private_Rider_serves_only_the_pinned_tools_build() => _settings.Rider.ToolsFolder.Must().BeNull();

   [XF] public void the_private_Rider_s_profile_is_in_the_temporary_folder_in_a_folder_named_after_the_one_the_primary_runs_from() =>
      _settings.Rider.ProfileDirectory.Must().Be(Path.Combine(Path.GetTempPath(), "Royder", "private-rider", new DirectoryInfo(AppContext.BaseDirectory).Name));
}
