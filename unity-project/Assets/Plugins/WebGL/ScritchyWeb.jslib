// JavaScript helpers for the WebGL build. Called from Patches.PrepareSceneLoader / EndSceneLoader.
mergeInto(LibraryManager.library, {
  SS_ShowLoader: function (delaySeconds) {
    if (typeof window !== "undefined" && typeof window.__ssSceneLoaderShow === "function") {
      window.__ssSceneLoaderShow(delaySeconds);
    }
  },
  SS_HideLoader: function () {
    if (typeof window !== "undefined" && typeof window.__ssSceneLoaderHide === "function") {
      window.__ssSceneLoaderHide();
    }
  },
});
