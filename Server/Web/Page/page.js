"use strict";

const $ = id => document.getElementById(id);
const minor = ["Debris", "Flag", "SpaceObject", "Unknown", "DroppedPart", "DroppedPartScience"];
let state = null;
let received = 0;
let offline = false;

// Players choose names, so text only ever goes into textContent.
function element(tag, text, className) {
  const made = document.createElement(tag);
  if (text !== undefined) made.textContent = text;
  if (className) made.className = className;
  return made;
}

function fill(id, children, empty) {
  $(id).replaceChildren(...(children.length ? children : [element($(id).tagName === "UL" ? "li" : "p", empty, "empty")]));
}

const number = value => Math.round(value).toLocaleString("en");
const joined = parts => parts.filter(Boolean).join(" · ");

async function post(action, body) {
  const response = await fetch("/api/" + action, {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body || {})
  });
  const answer = await response.json();
  return { ok: response.ok, message: answer.message };
}

// A Kerbin day has 6 hours and a year 426 days.
const two = value => String(Math.floor(value)).padStart(2, "0");
const hours = time => `${Math.floor(time % 21600 / 3600)}:${two(time % 3600 / 60)}`;
function date(time) {
  const day = Math.floor(time / 21600);
  return `Year ${Math.floor(day / 426) + 1}, day ${day % 426 + 1}`;
}

function showClock() {
  if (!state) return;
  const clock = state.clock;
  const time = Math.max(0, clock.time + (offline ? 0 : (performance.now() - received) / 1000 * clock.rate));
  $("date").textContent = date(time);
  $("time").textContent = `${hours(time)}:${two(time % 60)}`;
  const texts = {
    Warping: `Warp at ${number(clock.rate)}×` + (state.players.length > 1 && clock.slowest ? `, ${clock.slowest} is the slowest` : ""),
    Proposed: `${clock.proposer} wants to warp`,
    Idle: "One clock for everybody",
    Subspace: "The furthest player's time",
  };
  $("rate").textContent = texts[clock.state] || "";
  $("rate").classList.toggle("fast", clock.state === "Warping");
}

function showPlayers() {
  $("player-count").textContent = `${state.players.length} of ${state.maxPlayers}`;
  fill("players", state.players.map(player => {
    const item = element("li");
    item.append(element("b", player.name),
      element("div", joined([player.status, player.vessel]), "soft"),
      element("div", joined([player.agency, `${player.minutes} min`, `${player.pingMs} ms`]), "soft"));
    if (state.host) {
      const row = element("div", undefined, "row actions");
      for (const [action, title] of [["kick", "Kick"], ["ban", "Ban"]]) {
        const button = element("button", title, "danger");
        button.setAttribute("aria-label", `${title} ${player.name}`);
        button.addEventListener("click", () => confirmAction(action, player.name));
        row.append(button);
      }
      item.append(row);
    }
    return item;
  }), "Nobody is online.");
}

function showAgencies() {
  $("agency-count").textContent = state.agencies.length;
  fill("agencies", state.agencies.map(agency => {
    const item = element("li");
    item.append(element("b", agency.name), element("div", agency.members.join(", "), "soft"),
      element("div", `${number(agency.funds)} funds · ${number(agency.science)} science · ${number(agency.reputation)} reputation`, "soft"));
    return item;
  }), "No agencies yet.");
}

function showVessels() {
  const shown = state.vessels.filter(vessel => $("debris").checked || !minor.includes(vessel.type));
  $("vessel-count").textContent = state.vesselsHidden ? "" : shown.length;
  const bodies = [...new Set(shown.map(vessel => vessel.body))];
  fill("vessels", bodies.flatMap(body => {
    const list = element("ul", undefined, "list");
    list.append(...shown.filter(vessel => vessel.body === body).map(vessel => {
      const item = element("li");
      item.append(element("b", vessel.name),
        element("div", joined([vessel.type, vessel.situation.toLowerCase().replaceAll("_", " "), vessel.agency]), "soft"));
      return item;
    }));
    return [element("h3", body), list];
  }), state.vesselsHidden ? "Craft are hidden from other agencies on this server. The host sees them after logging in." : "No vessels.");
}

function showGoals() {
  fill("goals", state.goals.flatMap(list => {
    const goals = element("ul", undefined, "list");
    goals.append(...list.goals.sort((a, b) => a.done - b.done).map(goal => {
      const item = element("li", undefined, goal.done ? "done" : "");
      item.append(element("b", goal.text), element("div", goal.done ? `Done, ${goal.player}` : goal.player, "soft"));
      return item;
    }));
    return state.agencies.length > 1 ? [element("h3", list.agency), goals] : [goals];
  }), state.vesselsHidden ? "Only for the agency itself." : "No goals yet. Players write them in the game.");
}

function showMissions() {
  fill("missions", state.missions.map(entry => {
    const item = element("li", entry.text);
    item.append(element("div", `${date(entry.time)}, ${hours(entry.time)}`, "soft"));
    return item;
  }), state.vesselsHidden ? "The log would tell about hidden craft." : "Nothing happened yet.");
}

function showLog() {
  $("log-section").hidden = !state.host;
  if (!state.host) return;
  const log = $("log");
  const atEnd = log.scrollTop + log.clientHeight >= log.scrollHeight - 20;
  log.textContent = state.log.join("\n");
  if (atEnd) log.scrollTop = log.scrollHeight;
}

function show() {
  document.title = state.name;
  $("name").textContent = state.name;
  $("description").textContent = state.description;
  $("open-login").hidden = state.host || !state.canLogIn;
  $("logout").hidden = !state.host;
  $("host").hidden = !state.host;
  $("settings").replaceChildren(...state.settings.map(row => {
    const pair = element("div");
    pair.append(element("dt", row.name), element("dd", row.value));
    return pair;
  }));
  $("footer").textContent = joined([state.build, state.host && `${number(state.memoryMb)} MB of memory`]);
  showPlayers();
  showAgencies();
  showVessels();
  showGoals();
  showMissions();
  showLog();
  showClock();
}

function showAndKeepFocus() {
  const label = document.activeElement.ariaLabel;
  show();
  if (label) [...document.querySelectorAll(".actions button")].find(button => button.ariaLabel === label)?.focus({ preventScroll: true });
}

async function refresh() {
  try {
    const response = await fetch("/api/state");
    if (!response.ok) throw new Error(response.status);
    state = await response.json();
    received = performance.now();
    offline = false;
    if (!document.querySelector(".actions :active")) showAndKeepFocus();
  } catch {
    offline = true;
  }
  $("offline").hidden = !offline;
}

async function loop() {
  if (!document.hidden) await refresh();
  setTimeout(loop, state ? state.refreshMs : 5000);
}

async function act(action, body) {
  const answer = $("answer");
  let result;
  try {
    result = await post(action, body);
  } catch {
    result = { ok: false, message: "The server does not answer" };
  }
  answer.textContent = result.message;
  answer.classList.toggle("bad", !result.ok);
  answer.hidden = false;
  await refresh();
  return result.ok;
}

function confirmAction(action, player) {
  const texts = {
    kick: [`Kick ${player}?`, "The connection ends. The player can join again.", "Kick"],
    ban: [`Ban ${player}?`, "The connection ends, and the player cannot join again. To undo it, delete the line in LMPPlayerBans.txt.", "Ban"],
    stop: ["Save and stop the server?", state.container
      ? "The players lose their connection. Docker starts the server again, so this is a restart."
      : "The players lose their connection. Nobody can play until you start the server again on its computer.", "Save and stop"],
  };
  [$("question").textContent, $("consequence").textContent, $("yes").textContent] = texts[action];
  $("reason-row").hidden = !player;
  $("reason").value = "";
  $("confirm").onsubmit = () => act(action, player ? { player, reason: $("reason").value } : {});
  $("confirm").showModal();
}

$("open-login").addEventListener("click", () => {
  $("login-answer").hidden = true;
  $("login").showModal();
});
$("login").addEventListener("submit", async event => {
  event.preventDefault();
  $("login-button").disabled = true;
  try {
    const result = await post("login", { password: $("password").value });
    $("login-answer").textContent = result.message;
    $("login-answer").hidden = result.ok;
    if (result.ok) $("login").close();
  } catch {
    $("login-answer").textContent = "The server does not answer";
    $("login-answer").hidden = false;
  }
  $("password").value = "";
  $("login-button").disabled = false;
  await refresh();
});
for (const button of document.querySelectorAll("[data-close]")) button.addEventListener("click", () => button.closest("dialog").close());
$("logout").addEventListener("click", () => act("logout"));
$("say").addEventListener("submit", async event => {
  event.preventDefault();
  if (await act("say", { text: $("text").value })) $("text").value = "";
});
for (const button of document.querySelectorAll("[data-action]")) {
  button.addEventListener("click", () => button.dataset.action === "stop" ? confirmAction("stop") : act(button.dataset.action));
}
$("debris").addEventListener("change", showVessels);
document.addEventListener("visibilitychange", () => { if (!document.hidden) refresh(); });
setInterval(showClock, 200);
loop();
