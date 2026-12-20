using System.Text;
using Compze.Must;
using Compze.xUnitBDD;

// ReSharper disable InconsistentNaming

namespace DotNetAnalysisAndRefactoringMcp.Specifications.FailuresAfterAnEdit;

/// <summary>Another writer finishes the rename differently before Royder can recover it.</summary>
public class When_another_writer_changes_the_file_after_riders_write_fails(TheSandboxWithTheFixtureSolution sandbox)
{
   const string External = "namespace Shapes.Drawing.FailuresAfterAnEdit;\npublic abstract class ExternalBase { public abstract int Elevation(); public int Width => 5; }\n";
   static readonly RunOnce<RenameWithAMappedFile> Once = new();
   readonly RenameWithAMappedFile _the = Once.Result(() => new RenameWithAMappedFile(sandbox, "External", keepMapped: false,
                                                                                   file => File.WriteAllText(file, External)));

   [XF] public void recovery_leaves_the_other_writers_bytes_alone() => _the.Bytes.Must().SequenceEqual(Encoding.UTF8.GetBytes(External));
   [XF] public void rider_sees_the_external_change() => _the.Source.Must().Contain("Width => 5").NotContain("differs from disk");
   [XF] public void the_answer_warns_that_the_file_differs() => _the.Answer.Must().Contain("WARNING").Contain("ExternalBase.cs");
}
