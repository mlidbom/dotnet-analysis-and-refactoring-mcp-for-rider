package dev.magnus.royder.remotecloseworktree;

import com.intellij.ide.AppLifecycleListener;
import com.intellij.openapi.diagnostic.Logger;
import com.intellij.openapi.ui.DialogWrapperDialog;

import javax.swing.JLabel;
import javax.swing.text.JTextComponent;
import java.awt.*;
import java.awt.event.AWTEventListener;
import java.awt.event.ComponentEvent;
import java.awt.event.WindowEvent;
import java.util.StringJoiner;

/** Nobody sees the private Rider's prompts. Cancel keeps unsaved edits when "Cannot Save Files" offers to revert them. */
public final class ModalDialogs implements AppLifecycleListener, AWTEventListener {
   private static final Logger LOG = Logger.getInstance(ModalDialogs.class);

   @Override public void appStarted() {
      if (PrivateProjectStore.configured() == null) return;
      Toolkit.getDefaultToolkit().addAWTEventListener(this, AWTEvent.COMPONENT_EVENT_MASK);
      DialogForSpecifications.showIfRequested();
   }

   @Override public void appWillBeClosed(boolean restart) {
      Toolkit.getDefaultToolkit().removeAWTEventListener(this);
   }

   @Override public void eventDispatched(AWTEvent event) {
      if (event.getID() != ComponentEvent.COMPONENT_SHOWN || !(event.getSource() instanceof Dialog dialog)
          || !dialog.isModal() || !dialog.isShowing()) return;

      var wrapper = dialog instanceof DialogWrapperDialog peer ? peer.getDialogWrapper() : null;
      if (wrapper != null && wrapper.isModalProgress()) return;

      var text = new StringJoiner(" ");
      collectMessage(dialog, text);
      LOG.warn("Cancelling modal dialog [" + dialog.getTitle() + "] " + text);
      if (wrapper != null) wrapper.doCancelAction();
      else dialog.dispatchEvent(new WindowEvent(dialog, WindowEvent.WINDOW_CLOSING));
   }

   /** The save prompt puts the explanation in a label and the file errors in a read-only text pane. Omit input fields. */
   private static void collectMessage(Component component, StringJoiner message) {
      if (!component.isVisible()) return;
      if (component instanceof JLabel label) {
         if (label.getText() != null && !label.getText().isBlank()) message.add(label.getText());
      } else if (component instanceof JTextComponent text) {
         if (!text.isEditable() && !(text instanceof javax.swing.JPasswordField)) message.add(text.getText());
      } else if (component instanceof Container container) {
         for (var child : container.getComponents()) collectMessage(child, message);
      }
   }
}
