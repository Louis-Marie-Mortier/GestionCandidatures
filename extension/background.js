const HOST_NAME = "com.gestioncandidatures.native";
const MENU_ID = "add-to-applications";
const NOTIFICATION_ICON = browser.runtime.getURL("icon.svg");

browser.contextMenus.create({
  id: MENU_ID,
  title: "Ajouter à mes candidatures",
  contexts: ["page", "link", "selection"]
});

browser.contextMenus.onClicked.addListener(async (info, tab) => {
  if (info.menuItemId !== MENU_ID || !tab || typeof tab.id !== "number") {
    return;
  }

  try {
    const pages = await browser.tabs.executeScript(tab.id, {
      code: `(() => {
        const doctype = document.doctype;
        const prefix = doctype
          ? "<!DOCTYPE " + doctype.name
            + (doctype.publicId ? ' PUBLIC "' + doctype.publicId + '"' : "")
            + (doctype.systemId ? ' "' + doctype.systemId + '"' : "")
            + ">"
          : "";
        return prefix + document.documentElement.outerHTML;
      })()`
    });

    if (!pages || typeof pages[0] !== "string") {
      throw new Error("Firefox n'a pas pu lire le contenu de cette page.");
    }

    const result = await browser.runtime.sendNativeMessage(HOST_NAME, {
      title: tab.title || "",
      url: tab.url || "",
      html: pages[0]
    });

    if (result && result.cancelled === true) {
      await notify("Enregistrement annulé", "Aucune candidature n'a été enregistrée.");
      return;
    }

    if (!result || result.ok !== true) {
      throw new Error(result && result.error
        ? result.error
        : "Le programme Windows n'a pas confirme l'enregistrement.");
    }

    if (result.duplicate) {
      await notify("Candidature déjà trouvée", result.folderName);
    } else {
      let message = result.folderName;
      if (Number.isInteger(result.missingPlaceholdersCount) &&
          result.missingPlaceholdersCount > 0) {
        message += " — " + result.missingPlaceholdersCount
          + " champ(s) placeholder non trouvé(s).";
      }
      await notify("Candidature enregistrée", message);
    }
  } catch (error) {
    await notify("Impossible d'ajouter la candidature", error.message);
  }
});

async function notify(title, message) {
  await browser.notifications.create({
    type: "basic",
    iconUrl: NOTIFICATION_ICON,
    title,
    message: message || "Une erreur inattendue est survenue."
  });
}
