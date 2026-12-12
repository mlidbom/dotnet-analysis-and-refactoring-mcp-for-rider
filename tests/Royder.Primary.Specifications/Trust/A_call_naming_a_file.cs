using Compze.SystemCE;
using Compze.Must;
using Compze.xUnitBDD;
using Royder.Primary.Specifications.Harness;

// ReSharper disable InconsistentNaming

namespace Royder.Primary.Specifications.Trust;

/// <summary>
///   Which checkouts the primary opens in its private Rider for a call naming a file in them, no Rider having them open:
///   the main checkouts of the repositories its settings name, those directly in the folders of repositories they name,
///   and the linked worktrees Git registered for either. It refuses any other, naming what it trusts.
/// </summary>
public class A_call_naming_a_file : APrimaryWithStandInRiders
{
   protected ToolAnswer Answer { get; set; } = null!;

   private protected static ToolAnswer AnsweredByThePrivateRiderFor(string checkout) =>
      new($"The private Rider answered find_usages for {GitRepositories.SolutionOf(checkout)}", IsError: false);

   /// <summary>Whether <see cref="Answer"/> refuses the file in <paramref name="checkout"/>, naming the trusted repositories and folders.</summary>
   private protected Func<ToolAnswer, bool> RefusedAsUntrusted(string checkout) =>
      it => it.IsError && it.Text.ContainsOrdinal($"and {GitRepositories.FileIn(checkout)} is in none of them: "
                                         + $"{Repositories.Named}, every main Git checkout directly in {Repositories.FolderOfRepositories}.");

   public class in_a_main_checkout_its_settings_name : A_call_naming_a_file
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Answer = await CallNamingAFileIn(Repositories.Named);
      }

      [XF] public void is_answered_by_the_private_Rider_with_the_checkout_s_solution_open() => Answer.Must().Be(AnsweredByThePrivateRiderFor(Repositories.Named));
   }

   public class in_a_linked_worktree_of_that_repository : A_call_naming_a_file
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Answer = await CallNamingAFileIn(Repositories.Linked);
      }

      [XF] public void is_answered_by_the_private_Rider_with_the_linked_worktree_s_solution_open() => Answer.Must().Be(AnsweredByThePrivateRiderFor(Repositories.Linked));
   }

   public class in_a_main_checkout_directly_in_a_folder_of_repositories_its_settings_name : A_call_naming_a_file
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Answer = await CallNamingAFileIn(Repositories.Cloned);
      }

      [XF] public void is_answered_by_the_private_Rider_with_the_checkout_s_solution_open() => Answer.Must().Be(AnsweredByThePrivateRiderFor(Repositories.Cloned));
   }

   public class in_a_main_checkout_a_level_deeper_in_that_folder : A_call_naming_a_file
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Answer = await CallNamingAFileIn(Repositories.Nested);
      }

      [XF] public void is_refused_naming_what_the_primary_trusts() => Answer.Must().Satisfy(RefusedAsUntrusted(Repositories.Nested));
   }

   public class in_a_repository_its_settings_do_not_name : A_call_naming_a_file
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Answer = await CallNamingAFileIn(Repositories.Untrusted);
      }

      [XF] public void is_refused_naming_what_the_primary_trusts() => Answer.Must().Satisfy(RefusedAsUntrusted(Repositories.Untrusted));

      [XF] public void the_private_Rider_opens_nothing_for_it() => PrivateRider.Opened.Must().BeEmpty();
   }

   public class in_a_repository_its_settings_came_to_name_after_it_started : A_call_naming_a_file
   {
      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Settings["repositories"]!.AsArray().Add(Repositories.Untrusted);
         WriteTheSettings();
         Answer = await CallNamingAFileIn(Repositories.Untrusted);
      }

      [XF] public void is_answered_by_the_private_Rider_with_the_checkout_s_solution_open() => Answer.Must().Be(AnsweredByThePrivateRiderFor(Repositories.Untrusted));
   }

   /// <summary>A copy's <c>.git</c> file points at the folder Git keeps for the original, which points back at the original.</summary>
   public class in_a_copy_of_a_linked_worktree : A_call_naming_a_file
   {
      protected override bool ChangesTheRepositories => true;
      string _copy = null!;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         _copy = Repositories.CopyOfTheLinkedWorktree();
         Answer = await CallNamingAFileIn(_copy);
      }

      [XF] public void is_refused_naming_what_the_primary_trusts() => Answer.Must().Satisfy(RefusedAsUntrusted(_copy));
   }

   /// <summary>Until 2026-12-12 it was refused as untrusted, naming what the primary trusts, which the repository was.</summary>
   public class in_a_linked_worktree_that_was_removed : A_call_naming_a_file
   {
      protected override bool ChangesTheRepositories => true;

      public override async ValueTask InitializeAsync()
      {
         await base.InitializeAsync();
         Repositories.RemoveTheLinkedWorktree();
         Answer = await CallNamingAFileIn(Repositories.Linked);
      }

      [XF] public void is_refused_saying_that_the_file_s_folder_does_not_exist() =>
         Answer.Must().Satisfy(it => it.IsError && it.Text.ContainsOrdinal($"Royder opens on demand only checkouts that exist, and {Repositories.Linked}, the folder of "));
   }
}
