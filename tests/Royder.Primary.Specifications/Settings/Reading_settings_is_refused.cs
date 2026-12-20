using System.Text.Json;
using System.Text.Json.Nodes;
using Compze.Must;
using Compze.xUnitBDD;
using static Compze.Must.MustActions;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Settings;

/// <summary>Settings the primary refuses to start with, each saying why, so that a mistake in them is found at once.</summary>
public class Reading_settings_is_refused : ASettingsFile
{
   protected Action Reading => () => Read();

   public class when_the_primary_s_port_is_the_private_Rider_s_remote_development_port : Reading_settings_is_refused
   {
      public when_the_primary_s_port_is_the_private_Rider_s_remote_development_port() => Settings["port"] = 24931;

      [XF] public void saying_to_choose_separate_ports() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().StartWith("Choose separate primary, desktop, remote-development and backend ports");
   }

   public class when_the_desktop_port_is_among_the_private_Rider_backend_s_ten_ports : Reading_settings_is_refused
   {
      public when_the_desktop_port_is_among_the_private_Rider_backend_s_ten_ports() => Settings["desktopPort"] = 24941 + 9;

      [XF] public void saying_to_choose_separate_ports_including_each_backend_s_ten() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Contain("including each backend's ten-port range");
   }

   public class when_the_catalog_file_is_a_relative_path : Reading_settings_is_refused
   {
      public when_the_catalog_file_is_a_relative_path() => Settings["catalogFile"] = "catalog.json";

      [XF] public void saying_it_expected_an_absolute_path() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Be("Expected an absolute installation path: catalog.json");
   }

   public class when_they_have_a_property_the_primary_does_not : Reading_settings_is_refused
   {
      public when_they_have_a_property_the_primary_does_not() => Settings["idleSecond"] = 60;

      [XF] public void naming_that_property() => Invoking(Reading).Must().Throw<JsonException>().Which.Message.Must().Contain("'idleSecond'");
   }

   public class when_a_repository_is_no_main_Git_checkout : Reading_settings_is_refused
   {
      public when_a_repository_is_no_main_Git_checkout() => Settings["repositories"] = new JsonArray(InTheFolder("not a checkout"));

      [XF] public void saying_it_expected_a_main_Git_checkout_there() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Be($"Expected a main Git checkout at {InTheFolder("not a checkout")}.");
   }

   public class when_a_folder_of_repositories_does_not_exist : Reading_settings_is_refused
   {
      public when_a_folder_of_repositories_does_not_exist() => Settings["repositoryFolders"] = new JsonArray(InTheFolder("no such folder"));

      [XF] public void saying_it_expected_a_folder_of_repositories() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Be($"Expected an absolute folder of repositories: {InTheFolder("no such folder")}");
   }

   public class when_the_private_Rider_s_profile_is_in_the_everyday_Rider_s_JetBrains_folder : Reading_settings_is_refused
   {
      public when_the_private_Rider_s_profile_is_in_the_everyday_Rider_s_JetBrains_folder() =>
         Settings["rider"]!["profileDirectory"] = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JetBrains", "RoyderProfile");

      [XF] public void saying_it_must_be_outside_the_everyday_JetBrains_folders() =>
         Invoking(Reading).Must().Throw<ArgumentException>().Which.Message.Must().Contain("outside the everyday JetBrains directories");
   }

   public class when_a_managed_project_is_to_close_after_no_idle_time : Reading_settings_is_refused
   {
      public when_a_managed_project_is_to_close_after_no_idle_time() => Settings["idleSeconds"] = 0;

      [XF] public void saying_the_idle_time_must_be_positive() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Contain("The idle time and the time to answer within must be positive");
   }

   public class when_the_private_Rider_can_open_no_worktrees : Reading_settings_is_refused
   {
      public when_the_private_Rider_can_open_no_worktrees() => Settings["maxPrivateWorktrees"] = 0;

      [XF] public void reporting_the_allowed_range() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Contain("maxPrivateWorktrees must be between 1 and 9");
   }

   public class when_the_worktree_limit_counts_the_primary_s_port : Reading_settings_is_refused
   {
      public when_the_worktree_limit_counts_the_primary_s_port() => Settings["maxPrivateWorktrees"] = 10;

      [XF] public void reporting_the_allowed_range() =>
         Invoking(Reading).Must().Throw<InvalidDataException>().Which.Message.Must().Contain("maxPrivateWorktrees must be between 1 and 9");
   }
}
