(function () {
  "use strict";

  var app = document.getElementById("app");
  var canvas = document.getElementById("unity-canvas");
  var loading = document.getElementById("loading");
  var progressBar = document.getElementById("progressBar");
  var progressFill = document.getElementById("progressFill");
  var loadText = document.getElementById("loadText");
  var loadPercent = document.getElementById("loadPercent");
  var loadNote = document.getElementById("loadNote");
  var retryBtn = document.getElementById("retryBtn");
  var notice = document.getElementById("notice");
  var helpDialog = document.getElementById("helpDialog");
  var fullscreenBtn = document.getElementById("fullscreenBtn");
  var unityInstance = null;

  // The version lives in one place: <html data-game-version="...">.
  // Label spans use [data-version], so keep the two attribute names separate.
  var VERSION = document.documentElement.getAttribute("data-game-version") || "1.2.98d";
  Array.prototype.forEach.call(document.querySelectorAll("[data-version]"), function (el) {
    el.textContent = VERSION;
  });

  function cleanMessage(msg) {
    return String(msg == null ? "" : msg)
      .replace(/<br\s*\/?>/gi, "\n")
      .replace(/<[^>]*>/g, "")
      .trim();
  }

  function showNotice(msg, type) {
    var text = cleanMessage(msg);
    if (!text) return;
    var line = document.createElement("div");
    line.className = "notice-line" + (type === "error" ? " error" : "");
    line.textContent = text;
    notice.hidden = false;
    notice.appendChild(line);
    if (type !== "error") {
      window.setTimeout(function () {
        if (line.parentNode) line.parentNode.removeChild(line);
        if (!notice.children.length) notice.hidden = true;
      }, 6500);
    }
  }

  function focusGame() {
    try { canvas.focus({ preventScroll: true }); } catch (e) { canvas.focus(); }
  }

  function showLoadError(message) {
    showNotice(message, "error");
    loadText.textContent = "The game could not start.";
    loadNote.textContent = "Check your connection and that WebGL 2 is enabled, then reload the page.";
    retryBtn.hidden = false;
    loading.classList.remove("is-done");
    loading.hidden = false;
  }

  function setProgress(value) {
    var pct = Math.max(0, Math.min(100, Math.round(value * 100)));
    progressFill.style.width = pct + "%";
    progressBar.setAttribute("aria-valuenow", String(pct));
    loadPercent.textContent = pct + "%";
    if (pct < 8) {
      loadText.textContent = "Downloading the game engine…";
    } else if (pct < 96) {
      loadText.textContent = "Downloading the game…";
    } else {
      loadText.textContent = "Starting the game…";
    }
  }

  retryBtn.addEventListener("click", function () { window.location.reload(); });

  // ---------- Help dialog ----------
  helpDialog.addEventListener("click", function (event) {
    if (event.target === helpDialog) helpDialog.close();
  });
  helpDialog.addEventListener("close", function () {
    // Chrome restores focus to the Help button after the close event, so defer
    // the focus handoff to the game canvas to the next task.
    window.setTimeout(focusGame, 0);
  });
  document.getElementById("helpBtn").addEventListener("click", function () {
    if (typeof helpDialog.showModal === "function") helpDialog.showModal();
    else helpDialog.setAttribute("open", "");
  });

  // ---------- Fullscreen ----------
  var fullscreenTimer = null;

  function clearFullscreenTimer() {
    if (fullscreenTimer) {
      window.clearTimeout(fullscreenTimer);
      fullscreenTimer = null;
    }
  }

  function fullscreenUnavailable() {
    clearFullscreenTimer();
    showNotice("Fullscreen is not available in this browser. Use your browser menu instead.", "warning");
    focusGame();
  }

  if (!document.fullscreenEnabled || !app.requestFullscreen) {
    fullscreenBtn.hidden = true;
  } else {
    fullscreenBtn.addEventListener("click", function () {
      if (document.fullscreenElement) {
        var exitResult = document.exitFullscreen();
        if (exitResult && typeof exitResult.catch === "function") exitResult.catch(fullscreenUnavailable);
        return;
      }
      clearFullscreenTimer();
      try {
        var requestResult = app.requestFullscreen();
        if (requestResult && typeof requestResult.then === "function") {
          requestResult.then(function () {
            clearFullscreenTimer();
            if (!document.fullscreenElement) fullscreenUnavailable();
          }).catch(fullscreenUnavailable);
        }
        // Some embedded browsers never settle the fullscreen promise.
        fullscreenTimer = window.setTimeout(function () {
          fullscreenTimer = null;
          if (!document.fullscreenElement) fullscreenUnavailable();
        }, 900);
      } catch (e) {
        fullscreenUnavailable();
      }
    });
    document.addEventListener("fullscreenchange", function () {
      // Only a real entry clears the pending timer; a no-op event must not hide a failed request.
      if (document.fullscreenElement) clearFullscreenTimer();
      fullscreenBtn.textContent = document.fullscreenElement ? "Exit fullscreen" : "Fullscreen";
      if (!document.fullscreenElement && unityInstance) focusGame();
    });
    document.addEventListener("fullscreenerror", fullscreenUnavailable);
  }

  // ---------- Scene change loading cover ----------
  // The game calls these through the WebGL plugin while it fades out before a scene load.
  // The cover uses only opacity and transform changes, so it keeps animating on the
  // compositor while the game blocks the page main thread to load the next scene.
  var sceneLoader = document.getElementById("sceneLoader");

  window.__ssSceneLoaderShow = function (delaySeconds) {
    if (!sceneLoader) return;
    var delay = Number(delaySeconds);
    if (!(delay > 0)) delay = 0;
    sceneLoader.style.setProperty("--ss-delay", delay + "s");
    sceneLoader.classList.add("is-on");
    sceneLoader.setAttribute("aria-hidden", "false");
  };

  window.__ssSceneLoaderHide = function () {
    if (!sceneLoader) return;
    sceneLoader.style.setProperty("--ss-delay", "0s");
    sceneLoader.classList.remove("is-on");
    sceneLoader.setAttribute("aria-hidden", "true");
  };

  // ---------- Unity ----------
  var buildUrl = "Build";
  var baseName = "Scritchy Scratchy";
  var enc = encodeURIComponent;
  var cacheBust = "?v=35";
  var loaderUrl = buildUrl + "/" + enc(baseName) + ".loader.js" + cacheBust;
  var config = {
    arguments: [],
    dataUrl: buildUrl + "/" + enc(baseName) + ".data" + cacheBust,
    frameworkUrl: buildUrl + "/" + enc(baseName) + ".framework.js" + cacheBust,
    codeUrl: buildUrl + "/" + enc(baseName) + ".wasm" + cacheBust,
    streamingAssetsUrl: "StreamingAssets",
    companyName: "Lunch Money Games",
    productName: "Scritchy Scratchy",
    productVersion: VERSION,
    showBanner: showNotice,
    devicePixelRatio: Math.min(window.devicePixelRatio || 1, 2)
  };

  var script = document.createElement("script");
  script.src = loaderUrl;
  script.onload = function () {
    if (typeof window.createUnityInstance !== "function") {
      showLoadError("The game loader did not start.");
      return;
    }
    window.createUnityInstance(canvas, config, setProgress).then(function (instance) {
      unityInstance = instance;
      window.ScritchyScratchy = { instance: instance, version: VERSION };
      progressFill.style.width = "100%";
      loadPercent.textContent = "100%";
      loading.classList.add("is-done");
      window.setTimeout(function () { loading.hidden = true; }, 430);
      focusGame();
    }).catch(function (error) {
      var text = error && error.message ? error.message : String(error || "Unknown error");
      console.error("Scritchy Scratchy failed to load:", error);
      showLoadError(text);
    });
  };
  script.onerror = function () {
    showLoadError("Could not load the Unity loader script.");
  };
  document.body.appendChild(script);
})();
