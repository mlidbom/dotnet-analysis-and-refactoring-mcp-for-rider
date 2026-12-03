using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Worktrees;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Trust;

/// <summary>Whose checkouts the primary may open in its private Rider, by the <c>.git</c> directory of a main checkout.</summary>
public class Which_repositories_the_primary_trusts : AFolderOfGitRepositories
{
   readonly TrustedRepositories _trusted;

   public Which_repositories_the_primary_trusts() => _trusted = new TrustedRepositories(SettingsFile);

   [XF] public void a_repository_its_settings_name() => _trusted.GitDirectoryOf(GitDirectoryOf(Named)).Must().Be(GitDirectoryOf(Named));

   [XF] public void a_repository_its_settings_name_asked_for_in_another_case_spelled_as_the_settings_spell_it() =>
      _trusted.GitDirectoryOf(GitDirectoryOf(Named).ToUpperInvariant()).Must().Be(GitDirectoryOf(Named));

   [XF] public void a_main_checkout_directly_in_a_folder_its_settings_name() => _trusted.GitDirectoryOf(GitDirectoryOf(Cloned)).Must().Be(GitDirectoryOf(Cloned));

   [XF] public void not_a_main_checkout_a_level_deeper_in_that_folder() => _trusted.GitDirectoryOf(GitDirectoryOf(Nested)).Must().BeNull();

   [XF] public void not_a_repository_its_settings_do_not_name() => _trusted.GitDirectoryOf(GitDirectoryOf(Untrusted)).Must().BeNull();

   [XF] public void a_refusal_names_the_repositories_then_the_folders() =>
      _trusted.Described.Must().Be($"{Named}, every main Git checkout directly in {FolderOfRepositories}");

   public class once_its_settings_name_another_repository : Which_repositories_the_primary_trusts
   {
      public once_its_settings_name_another_repository() => TrustInTheSettings(repositories: [Named, Untrusted], folders: [FolderOfRepositories]);

      [XF] public void that_repository_too_with_no_restart() => _trusted.GitDirectoryOf(GitDirectoryOf(Untrusted)).Must().Be(GitDirectoryOf(Untrusted));
   }
}
