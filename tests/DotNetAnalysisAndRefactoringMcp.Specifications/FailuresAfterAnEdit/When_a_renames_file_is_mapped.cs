using System.Text;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.FailuresAfterAnEdit;

/// <summary>A mapping prevents Rider from writing a renamed base method, then goes away.</summary>
public class When_a_renames_file_is_mapped(TheSandboxWithTheFixtureSolution sandbox)
{
   static readonly RunOnce<RenameWithAMappedFile> Once = new();
   readonly RenameWithAMappedFile _the = Once.Result(() => new RenameWithAMappedFile(sandbox, "Mapped", keepMapped: false));

   [XF] public void both_the_base_and_override_reach_disk() =>
      _the.Answer.Must().Contain("Changed 2 files").NotContain("WARNING");

   [XF] public void the_base_keeps_its_utf8_byte_order_mark_and_crlf() =>
      _the.Bytes.Must().SequenceEqual(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(_the.Renamed)));

   [XF] public void the_override_holds_the_rename_too() => _the.Override.Must().Contain("override int Elevation()");

   [XF] public void rider_sees_the_renamed_method() => _the.Source.Must().Contain("abstract int Elevation()").NotContain("differs from disk");

   [XF] public void the_frontends_backup_has_gone() => _the.BackupExists.Must().BeFalse();
}
