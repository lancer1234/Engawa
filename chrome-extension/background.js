const ENDPOINT = "http://127.0.0.1:19845/local-send";

async function sendToPhone(targetUrl, tabId) {
  if (!targetUrl || (!targetUrl.startsWith("http://") && !targetUrl.startsWith("https://"))) {
    return;
  }
  try {
    const res = await fetch(`${ENDPOINT}?target=${encodeURIComponent(targetUrl)}`);
    if (res.ok && tabId) {
      chrome.action.setBadgeText({ text: "OK", tabId });
      chrome.action.setBadgeBackgroundColor({ color: "#30d158", tabId });
      setTimeout(() => chrome.action.setBadgeText({ text: "", tabId }), 1800);
    }
  } catch (e) {
    if (tabId) {
      chrome.action.setBadgeText({ text: "!", tabId });
      chrome.action.setBadgeBackgroundColor({ color: "#ff453a", tabId });
      setTimeout(() => chrome.action.setBadgeText({ text: "", tabId }), 2200);
    }
  }
}

chrome.runtime.onInstalled.addListener(() => {
  chrome.contextMenus.create({
    id: "rib-send-page",
    title: "傳送此網頁到手機 (RemoteInputBridge)",
    contexts: ["page"]
  });
  chrome.contextMenus.create({
    id: "rib-send-link",
    title: "傳送此連結到手機 (RemoteInputBridge)",
    contexts: ["link"]
  });
});

chrome.contextMenus.onClicked.addListener((info, tab) => {
  const url = info.menuItemId === "rib-send-link" ? info.linkUrl : (info.pageUrl || tab?.url);
  sendToPhone(url, tab?.id);
});

chrome.action.onClicked.addListener((tab) => {
  if (tab && tab.url) {
    sendToPhone(tab.url, tab.id);
  }
});
