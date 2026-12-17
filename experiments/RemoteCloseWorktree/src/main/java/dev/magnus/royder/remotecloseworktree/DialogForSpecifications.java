package dev.magnus.royder.remotecloseworktree;

import com.intellij.openapi.application.ApplicationManager;
import com.intellij.openapi.diagnostic.Logger;
import com.intellij.openapi.ui.DialogWrapper;

import javax.swing.*;
import java.awt.BorderLayout;

/** A prompt like Rider's "Cannot Save Files", shown only in the private Rider of verify_on_demand.py --check-dialog. */
final class DialogForSpecifications extends DialogWrapper {
   private DialogForSpecifications() {
      super(false);
      init();
      setTitle("Royder save prompt");
      setOKButtonText("Revert Changes");
      setCancelButtonText("Close");
   }

   @Override protected JComponent createCenterPanel() {
      var panel = new JPanel(new BorderLayout());
      panel.add(new JLabel("Cannot save the following file"), BorderLayout.NORTH);
      var errors = new JTextPane();
      errors.setText("Caller.cs could not be written");
      errors.setEditable(false);
      panel.add(new JScrollPane(errors), BorderLayout.CENTER);
      return panel;
   }

   static void showIfRequested() {
      if (!"true".equals(System.getenv("ROYDER_SHOW_DIALOG_FOR_SPECIFICATIONS"))) return;
      ApplicationManager.getApplication().invokeLater(() -> {
         var prompt = new DialogForSpecifications();
         var cancelled = !prompt.showAndGet() && prompt.getExitCode() == CANCEL_EXIT_CODE;
         Logger.getInstance(DialogForSpecifications.class).info("Royder save prompt returned Cancel = " + cancelled);
      });
   }
}
