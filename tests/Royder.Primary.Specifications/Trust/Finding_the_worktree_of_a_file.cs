using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Worktrees;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Trust;

/// <summary>
///   The registered worktree a file a call names is in, which the primary opens in its private Rider: a trusted
///   repository's main checkout, or a linked worktree Git registered for it. None for any other file.
/// </summary>
public class Finding_the_worktree_of_a_file : AFolderOfGitRepositories
{
   private protected RegisteredWorktree? WorktreeOf(string checkout) => RegisteredWorktree.Find(Path.Combine(checkout, AFile), new TrustedRepositories(SettingsFile));

   public class in_a_trusted_main_checkout : Finding_the_worktree_of_a_file
   {
      readonly RegisteredWorktree? _found;

      public in_a_trusted_main_checkout() => _found = WorktreeOf(Named);

      [XF] public void finds_the_checkout() => _found!.Root.Must().Be(Named);

      [XF] public void finds_it_a_main_checkout() => _found!.IsMainCheckout.Must().BeTrue();
   }

   public class in_a_linked_worktree_of_a_trusted_repository : Finding_the_worktree_of_a_file
   {
      readonly RegisteredWorktree? _found;

      public in_a_linked_worktree_of_a_trusted_repository() => _found = WorktreeOf(Linked);

      [XF] public void finds_the_linked_worktree() => _found!.Root.Must().Be(Linked);

      [XF] public void finds_its_git_directory_in_the_repository_s_own() =>
         _found!.GitDirectory.Must().Be(Path.Combine(GitDirectoryOf(Named), "worktrees", Path.GetFileName(Linked)));

      [XF] public void finds_it_no_main_checkout() => _found!.IsMainCheckout.Must().BeFalse();
   }

   public class in_an_untrusted_repository : Finding_the_worktree_of_a_file
   {
      [XF] public void finds_none() => WorktreeOf(Untrusted).Must().BeNull();
   }

   /// <summary>A copy's <c>.git</c> file points at the linked worktree's folder in the repository, which points back at the original.</summary>
   public class in_a_copy_of_a_linked_worktree : Finding_the_worktree_of_a_file
   {
      readonly string _copy;

      public in_a_copy_of_a_linked_worktree()
      {
         _copy = Linked + " copy";
         Directory.CreateDirectory(_copy);
         foreach(var file in Directory.EnumerateFiles(Linked)) File.Copy(file, Path.Combine(_copy, Path.GetFileName(file)));
      }

      [XF] public void finds_none() => WorktreeOf(_copy).Must().BeNull();
   }

   public class in_a_linked_worktree_removed_and_added_again_at_the_same_path : Finding_the_worktree_of_a_file
   {
      readonly RegisteredWorktree? _before;
      readonly RegisteredWorktree? _after;

      public in_a_linked_worktree_removed_and_added_again_at_the_same_path()
      {
         _before = WorktreeOf(Linked);
         Git(Named, "worktree", "remove", Linked);
         Git(Named, "worktree", "add", "--quiet", Linked);
         _after = WorktreeOf(Linked);
      }

      [XF] public void finds_it_at_the_same_root() => _after!.Root.Must().Be(_before!.Root);

      [XF] public void finds_another_registration_than_before() => _after.Must().Satisfy(it => it != _before);
   }
}
