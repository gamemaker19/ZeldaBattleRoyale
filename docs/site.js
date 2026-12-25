// Shared page chrome and components, so their markup is defined once. Load with <script src="site.js" defer></script>
(function () {
  // Resolves site links against this script's folder, so pages in subfolders work too
  const base = document.currentScript.src;
  const url = (path) => new URL(path, base).href;
  // Pages opened from disk are the offline copy. To view the online site from disk, ?online=1 turns online mode on for the rest of
  // the tab's visit, and ?online=0 turns it off
  const onlineParam = new URLSearchParams(location.search).get("online");
  let forceOnline = onlineParam === "1";
  // Storage throws when the browser blocks site data, so then the param only applies to its own page
  try {
    if (onlineParam === "1") sessionStorage.setItem("online", "1");
    else if (onlineParam === "0") sessionStorage.removeItem("online");
    forceOnline = sessionStorage.getItem("online") === "1";
  } catch {}
  const isOffline = location.protocol === "file:" && !forceOnline;
  // Every GitHub link on the site goes through this, so renaming or forking the repo is a one line change.
  // <a data-github="releases/tag/v0.1"> links to that path in the repo, and an empty data-github to the repo itself
  const githubRepo = "https://github.com/gamemaker19/ZeldaBattleRoyale";
  // The online site is the repo's GitHub Pages site, i.e. https://gamemaker19.github.io/ZeldaBattleRoyale/. A custom domain would replace this
  const [, githubOwner, githubRepoName] = githubRepo.match(/github\.com\/([^/]+)\/([^/]+)/);
  const onlineSite = `https://${githubOwner.toLowerCase()}.github.io/${githubRepoName}/`;
  // This page on the online site, i.e. https://gamemaker19.github.io/ZeldaBattleRoyale/items/hammer.html
  const onlinePage = new URL(location.href.slice(url("./").length).split(/[?#]/)[0], onlineSite).href;

  const navLinks = [
    ["index.html", "Home"],
    ["how_to_play.html", "Basics"],
    ["items.html", "Items"],
    ["map_features.html", "Map Features"],
    ["advanced.html", "Advanced"],
    ["netplay.html", "Netplay"],
    ["modding_and_tools.html", "Modding"],
    ["faq.html", "FAQ"],
    ["credits.html", "Credits"],
  ];

  // Standalone pages, in a dropdown after the nav links
  const miscLinks = [
    ["system_requirements.html", "System Requirements"],
    ["internet_server.html", "Hosting an Internet Server"],
    ["presets.html", "Preset Viewer"],
    ["release_history.html", "Release History"],
    ["ai_disclaimer.html", "AI Disclaimer"],
  ];

  function getActivePage() {
    const path = location.pathname;
    if (path.includes("/items/")) return "items.html";
    const file = path.substring(path.lastIndexOf("/") + 1);
    return file === "" ? "index.html" : file;
  }

  function renderHeader() {
    const header = document.getElementById("hero");
    if (!header) return;
    const active = getActivePage();
    const links = navLinks.map(([page, label]) => {
      const current = page === active ? ' class="active" aria-current="page"' : "";
      return `<a href="${url(page)}"${current}>${label}</a>`;
    }).join("\n");
    header.insertAdjacentHTML("afterbegin",
      `<a href="${url("index.html")}"><img id="logo" src="${url("logo.png")}" width="762" height="192" alt="The Legend of Zelda: Battle Royale" /></a>
      <nav id="nav">${links}</nav>`);
    document.getElementById("nav").append(createMiscMenu());
    header.classList.add("rendered");
    if (isOffline) {
      document.body.insertAdjacentHTML("afterbegin",
        `<p class="offline-notice">This is an offline copy of the website, bundled with the game since the website/repo may not last forever.<br>
        The online version, with the latest updates and downloads, is at <a href="${onlineSite}">${onlineSite}</a></p>`);
    }
  }

  function renderGithubLinks() {
    for (const a of document.querySelectorAll("a[data-github]")) {
      a.href = a.dataset.github ? `${githubRepo}/${a.dataset.github}` : githubRepo;
    }
  }

  function renderFooter() {
    const footer = document.querySelector("footer");
    if (!footer) return;
    footer.innerHTML =
      `<div class="divider"><span class="gem"></span></div>
      <p>Not affiliated with Nintendo in any way. Zelda IP and assets belong to Nintendo. See <a href="${url("credits.html")}">Credits</a> for community work.</p>
      <p>AI coding agents were used in the making of this project and website. See the <a href="${url("ai_disclaimer.html")}">AI disclaimer page</a>.</p>
      <p>Source code available on <a href="${githubRepo}">GitHub</a>. (MIT License)</p>`;
  }

  // <dl class="item-stats" data-rarity="..." data-damage="..." data-magic="..."></dl>, where each field is optional.
  // With data-icon and data-name too (single item pages), it's wrapped in a header row led by the item's icon and name
  function renderItemStats() {
    const fields = [["rarity", "Rarity"], ["damage", "Damage"], ["magic", "Magic"]];
    for (const dl of document.querySelectorAll(".item-stats")) {
      if (dl.dataset.name) {
        const header = document.createElement("div");
        header.className = "item-header";
        const icon = document.createElement("span");
        icon.className = "item-icon";
        icon.style.setProperty("--i", dl.dataset.icon);
        const name = document.createElement("h2");
        name.textContent = dl.dataset.name;
        const title = document.createElement("div");
        title.className = "item-header-title";
        title.append(icon, name);
        dl.before(header);
        header.append(title, dl);
      }
      for (const [key, label] of fields) {
        const value = dl.dataset[key];
        if (!value) continue;
        const row = document.createElement("div");
        const dt = document.createElement("dt");
        const dd = document.createElement("dd");
        dt.textContent = label;
        if (key === "damage") appendWithHearts(dd, value);
        else if (key === "rarity") appendWithRarities(dd, value);
        else dd.textContent = value;
        row.append(dt, dd);
        dl.append(row);
      }
    }
  }

  // Colors rarity tiers, i.e. "Rare (randomized)". Elsewhere they're tagged by hand: <span class="rarity-very-rare">very rare</span>
  function appendWithRarities(parent, text) {
    const tierRegex = /very common|very rare|uncommon|common|rare/gi;
    let last = 0;
    for (const match of text.matchAll(tierRegex)) {
      parent.append(text.slice(last, match.index));
      const tier = document.createElement("span");
      tier.className = "rarity-" + match[0].toLowerCase().replace(" ", "-");
      tier.textContent = match[0];
      parent.append(tier);
      last = match.index + match[0].length;
    }
    parent.append(text.slice(last));
  }

  // Draws heart amounts like "1½" as heart images, leaving the rest as text. Multipliers ("2×") and zero stay as text
  function appendWithHearts(parent, text) {
    const amountRegex = /(\d*)½|(\d+)(?![\d×])/g;
    let last = 0;
    for (const match of text.matchAll(amountRegex)) {
      const whole = parseInt(match[1] ?? match[2] ?? "0", 10) || 0;
      const half = match[0].endsWith("½");
      if (whole === 0 && !half) continue;
      parent.append(text.slice(last, match.index));
      parent.append(createHearts(whole, half, match[0]));
      last = match.index + match[0].length;
    }
    parent.append(text.slice(last));
  }

  function createHearts(whole, half, label) {
    const hearts = document.createElement("span");
    hearts.className = "hearts";
    hearts.setAttribute("role", "img");
    hearts.setAttribute("aria-label", `${label} ${whole === 1 && !half ? "heart" : "hearts"}`);
    for (let i = 0; i < whole + (half ? 1 : 0); i++) {
      const heart = document.createElement("span");
      heart.className = half && i === whole ? "heart half" : "heart";
      hearts.append(heart);
    }
    return hearts;
  }

  // Items index cards: <a class="item-card" data-rarity="Rare (randomized)">. A colored rupee after the name, skipped when the
  // value has no single tier (i.e. rupees, whose bundles differ)
  function renderCardRarities() {
    for (const card of document.querySelectorAll(".item-card[data-rarity]")) {
      const tiers = card.dataset.rarity.match(/very common|very rare|uncommon|common|rare/gi);
      const name = card.querySelector("strong");
      if (!tiers || tiers.length !== 1 || !name) continue;
      const dot = document.createElement("span");
      dot.className = "rarity-dot rarity-" + tiers[0].toLowerCase().replace(" ", "-");
      // No title, since the rarity tooltip covers hovering it
      dot.setAttribute("role", "img");
      dot.setAttribute("aria-label", "Rarity: " + card.dataset.rarity);
      name.append(dot);
    }
  }

  const rarityTiers = [
    ["very-common", "Very common"],
    ["common", "Common"],
    ["uncommon", "Uncommon"],
    ["rare", "Rare"],
    ["very-rare", "Very rare"],
  ];

  // Hovering any rarity tier (colored text or an item card's rupee) explains the tiers, with the hovered one highlighted.
  // One shared tooltip, shown and placed on hover, so tagged rarities need no extra markup
  function setUpRarityTooltip() {
    const tierSelector = rarityTiers.map(([key]) => ".rarity-" + key).join(",");
    const tip = document.createElement("div");
    tip.className = "rarity-tooltip";
    tip.setAttribute("role", "tooltip");
    const items = rarityTiers.map(([key, label]) =>
      `<li data-tier="${key}"><span class="rarity-dot rarity-${key}"></span><span class="rarity-${key}">${label}</span></li>`).join("");
    tip.innerHTML =
      `<p>Rarity is how often an item turns up in chests and shops, from most to least likely. Each item's can be changed in the Item Switch in Custom Settings.</p>
      <ul>${items}</ul>`;
    document.body.append(tip);

    let current = null;
    function hide() {
      current = null;
      tip.classList.remove("visible");
    }
    function show(target) {
      current = target;
      const tier = rarityTiers.find(([key]) => target.classList.contains("rarity-" + key))[0];
      for (const li of tip.querySelectorAll("li")) li.classList.toggle("current", li.dataset.tier === tier);
      tip.classList.add("visible");
      // Below the hovered text, or above it if there's no room, kept inside the window
      const anchor = target.getBoundingClientRect();
      const box = tip.getBoundingClientRect();
      const margin = 8;
      const left = Math.min(Math.max(anchor.left + anchor.width / 2 - box.width / 2, margin), window.innerWidth - box.width - margin);
      let top = anchor.bottom + margin;
      if (top + box.height > window.innerHeight - margin) top = Math.max(anchor.top - box.height - margin, margin);
      tip.style.left = left + "px";
      tip.style.top = top + "px";
    }

    // The tooltip ignores the pointer (see styles.css), so moving onto anything else hides it
    document.addEventListener("mouseover", (e) => {
      const target = e.target.closest(tierSelector);
      if (target === current) return;
      if (target) show(target);
      else hide();
    });
    window.addEventListener("scroll", hide, { passive: true });
  }

  // Control tokens in page text, named by their default key so there's one spelling per control: "Press [X] to lift a bush" becomes
  // "Press the action key (X by default) to lift a bush". Only the first of each on a page shows the default key. Menu tokens
  // ([MENU_X]) are just the key. Unknown bracketed text, like [OPT], is left alone. Keep in sync with Bindings.cs defaults
  const gameplayControls = {
    X: ["action key", "X"],
    ROLL: ["roll key", "X"],
    C: ["attack key", "C"],
    Z: ["item key", "Z"],
    A: ["previous item key", "A"],
    S: ["next item key", "S"],
    D: ["toss key", "D"],
    TAB: ["map key", "Tab"],
    ESC: ["menu key", "Escape"],
    T: ["team chat key", "T"],
    Y: ["all chat key", "Y"],
    Q: ["voice movement key", "Q"],
    W: ["voice needs key", "W"],
    E: ["voice combat key", "E"],
    M: ["big map key", "M"],
  };
  const menuControls = { MENU_X: "X", MENU_C: "C", MENU_Z: "Z", MENU_A: "A", MENU_S: "S", MENU_D: "D" };

  function createKbd(key) {
    const kbd = document.createElement("kbd");
    kbd.textContent = key;
    return kbd;
  }

  function renderControls() {
    const tokenRegex = /\[([A-Z_]+)\]/g;
    const skip = "code, pre, kbd, script, style";
    const blockSelector = "p, li, td, th, dd, dt, caption, figcaption, h1, h2, h3, h4, blockquote";
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT, {
      acceptNode: (node) => node.parentElement.closest(skip) ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT,
    });
    // Text so far in each block, to tell whether a token starts a sentence and needs a capital
    const blockText = new Map();
    const shown = new Set();
    const pending = [];
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const block = node.parentElement.closest(blockSelector);
      const before = blockText.get(block) ?? "";
      if (tokenRegex.test(node.nodeValue)) pending.push([node, before]);
      tokenRegex.lastIndex = 0;
      blockText.set(block, before + node.nodeValue);
    }

    for (const [node, blockBefore] of pending) {
      const text = node.nodeValue;
      const fragment = document.createDocumentFragment();
      let last = 0;
      for (const match of text.matchAll(tokenRegex)) {
        const token = match[1];
        if (!(token in gameplayControls) && !(token in menuControls)) continue;
        fragment.append(text.slice(last, match.index));
        last = match.index + match[0].length;
        if (token in menuControls) {
          fragment.append(createKbd(menuControls[token]));
          continue;
        }
        const [name, key] = gameplayControls[token];
        const startsSentence = /(^|[.!?]["')]*)\s*$/.test(blockBefore + text.slice(0, match.index));
        fragment.append((startsSentence ? "The " : "the ") + name);
        if (!shown.has(token)) {
          shown.add(token);
          fragment.append(" (", createKbd(key), " by default)");
        }
      }
      if (last === 0) continue;
      fragment.append(text.slice(last));
      node.replaceWith(fragment);
    }
  }

  function setMenuOpen(menu, open) {
    menu.classList.toggle("open", open);
    menu.querySelector("button").setAttribute("aria-expanded", open);
  }

  function closeMenus() {
    for (const menu of document.querySelectorAll(".bar-menu.open")) setMenuOpen(menu, false);
  }

  function createBarMenu(className, label, items) {
    const menu = document.createElement("div");
    menu.className = "bar-menu " + className;
    const button = document.createElement("button");
    button.type = "button";
    button.setAttribute("aria-expanded", "false");
    const text = document.createElement("span");
    text.textContent = label;
    button.append(text, " ▾");
    const list = document.createElement("div");
    list.className = "bar-menu-list";
    const links = items.map(([href, itemLabel]) => {
      const a = document.createElement("a");
      a.href = href;
      a.textContent = itemLabel;
      return a;
    });
    list.append(...links);
    menu.append(button, list);
    button.addEventListener("click", () => {
      const open = !menu.classList.contains("open");
      closeMenus();
      setMenuOpen(menu, open);
    });
    list.addEventListener("click", (e) => {
      if (e.target.closest("a")) setMenuOpen(menu, false);
    });
    return { menu, text, links };
  }

  function createMiscMenu() {
    const active = getActivePage();
    const misc = createBarMenu("misc", "Misc", miscLinks.map(([page, label]) => [url(page), label]));
    miscLinks.forEach(([page], i) => misc.links[i].classList.toggle("active", page === active));
    misc.menu.classList.toggle("active", miscLinks.some(([page]) => page === active));
    return misc.menu;
  }

  // A slim bar pinned to the top once the header's nav scrolls away, so other sections and pages are a click away.
  // It lists the page's .toc links inline, or in a menu when they don't fit, with the section being read highlighted
  function renderStickyBar() {
    const nav = document.getElementById("nav");
    if (!nav) return;
    const bar = document.createElement("div");
    bar.id = "stickybar";
    // The page links scroll sideways when they don't fit, so the misc menu sits outside them, where its dropdown isn't clipped
    const pagesRow = document.createElement("nav");
    pagesRow.className = "bar-row";
    const pagesList = document.createElement("div");
    pagesList.className = "bar-pages";
    const inner = document.createElement("div");
    inner.className = "bar-row bar-page";
    pagesRow.append(pagesList, createMiscMenu());
    bar.append(pagesRow);

    const home = document.createElement("a");
    home.className = "bar-home";
    home.href = url("index.html");
    home.innerHTML = `<img src="${url("icon.png")}" alt="Home" />`;
    pagesList.append(home);
    const active = getActivePage();
    for (const [page, label] of navLinks) {
      const a = document.createElement("a");
      a.href = url(page);
      a.textContent = label;
      if (page === active) a.className = "active";
      pagesList.append(a);
    }

    const title = document.createElement("a");
    title.className = "bar-title";
    title.href = "#top";
    title.title = "Back to top";
    title.textContent = document.title.split(" - ")[0];
    title.addEventListener("click", (e) => {
      e.preventDefault();
      window.scrollTo(0, 0);
    });
    inner.append(title);

    const tocLinks = [...document.querySelectorAll(".toc a")];
    const sectionItems = tocLinks.map((a) => [a.getAttribute("href"), a.textContent]);
    const inlineLinks = sectionItems.map(([href, label]) => {
      const a = document.createElement("a");
      a.href = href;
      a.textContent = label;
      return a;
    });
    const inline = document.createElement("nav");
    inline.className = "bar-sections";
    inline.append(...inlineLinks);
    const sectionsMenu = createBarMenu("sections", "Sections", sectionItems);
    // The second row, for the page's own sections, only shows on pages with a toc
    if (tocLinks.length) {
      inner.append(inline, sectionsMenu.menu);
      bar.append(inner);
    }
    document.body.append(bar);

    const targets = sectionItems.map(([href]) => document.getElementById(href.slice(1)));
    let activeIndex = -1;
    function setActiveSection(index) {
      if (index === activeIndex) return;
      activeIndex = index;
      for (const links of [inlineLinks, sectionsMenu.links]) links.forEach((a, i) => a.classList.toggle("active", i === index));
      sectionsMenu.text.textContent = index >= 0 ? sectionItems[index][1] : "Sections";
    }

    // The section being read is the lowest one whose top has passed under the bar, or the lowest of all at the page's end.
    // Picked by position, since a toc's order can differ from its sections'
    function update() {
      const shown = nav.getBoundingClientRect().bottom < 0;
      bar.classList.toggle("visible", shown);
      if (!shown) for (const menu of bar.querySelectorAll(".bar-menu.open")) setMenuOpen(menu, false);
      const threshold = bar.offsetHeight + 40;
      const atBottom = window.innerHeight + window.scrollY >= document.documentElement.scrollHeight - 2;
      let best = -1;
      let bestTop = -Infinity;
      targets.forEach((target, i) => {
        if (!target) return;
        const top = target.getBoundingClientRect().top;
        if ((atBottom || top <= threshold) && top > bestTop) {
          best = i;
          bestTop = top;
        }
      });
      setActiveSection(best);
    }

    // Also sets --bar-height, which section links leave room for when they jump
    function fit() {
      inner.classList.remove("collapsed");
      inner.classList.toggle("collapsed", inline.scrollWidth > inline.clientWidth);
      document.documentElement.style.setProperty("--bar-height", bar.offsetHeight + "px");
    }

    document.addEventListener("click", (e) => {
      if (!e.target.closest(".bar-menu")) closeMenus();
    });
    document.addEventListener("keydown", (e) => {
      if (e.key === "Escape") closeMenus();
    });
    window.addEventListener("scroll", update, { passive: true });
    window.addEventListener("resize", () => {
      fit();
      update();
    });
    // The pixel font changes the links' widths once it loads
    document.fonts.ready.then(fit);
    fit();
    update();
  }

  // A copy button in the corner of every code block. The block is wrapped so the button stays put while the code scrolls
  function setUpCopyButtons() {
    for (const pre of document.querySelectorAll("pre")) {
      const code = pre.querySelector("code") ?? pre;
      const wrapper = document.createElement("div");
      wrapper.className = "code-block";
      pre.before(wrapper);
      wrapper.append(pre);
      const button = document.createElement("button");
      button.type = "button";
      button.className = "copy-button";
      button.title = "Copy";
      button.setAttribute("aria-label", "Copy");
      button.innerHTML =
        `<svg class="copy-icon" viewBox="0 0 16 16" width="16" height="16" aria-hidden="true"><rect x="5" y="5" width="9" height="9" rx="1"/><path d="M11 5V3a1 1 0 0 0-1-1H3a1 1 0 0 0-1 1v7a1 1 0 0 0 1 1h2"/></svg>` +
        `<svg class="check-icon" viewBox="0 0 16 16" width="16" height="16" aria-hidden="true"><path d="M3 8.5l3.5 3.5L13 4.5"/></svg>`;
      wrapper.append(button);
      // Kept left of a vertical scrollbar, whose width depends on the browser and OS (0 for overlay scrollbars)
      const placeButton = () => {
        const border = pre.clientLeft * 2;
        button.style.right = 6 + pre.offsetWidth - pre.clientWidth - border + "px";
      };
      new ResizeObserver(placeButton).observe(pre);
      let resetTimer = 0;
      button.addEventListener("click", async () => {
        try {
          await navigator.clipboard.writeText(code.textContent);
          button.classList.add("copied");
          button.title = "Copied!";
          clearTimeout(resetTimer);
          resetTimer = setTimeout(() => {
            button.classList.remove("copied");
            button.title = "Copy";
          }, 1500);
        } catch {
          // No clipboard access (i.e. an insecure page), so select the text for a manual copy instead
          const range = document.createRange();
          range.selectNodeContents(code);
          getSelection().removeAllRanges();
          getSelection().addRange(range);
        }
      });
    }
  }

  // Offline copies of the site (opened from file://, i.e. the one bundled with the game) drop what needs the internet or the
  // full site: .web-only elements, like the trailer and links into the editor docs subsite, and download buttons, which point online
  function removeOnlineOnly() {
    if (!isOffline) return;
    for (const el of document.querySelectorAll(".web-only")) el.remove();
    for (const downloads of document.querySelectorAll(".downloads")) {
      const p = document.createElement("p");
      p.className = "downloads-offline";
      p.innerHTML = `Download the latest version on the <a href="${onlinePage}">online version of this page</a>.`;
      downloads.replaceWith(p);
    }
  }

  // <details> dropdowns stay open on their own, so close them on a click elsewhere
  function setUpDownloadDropdowns() {
    document.addEventListener("click", (e) => {
      for (const details of document.querySelectorAll(".download-more[open]")) {
        if (!details.contains(e.target)) details.open = false;
      }
    });
  }

  // Collapsible sections (i.e. FAQ questions) keep their open/closed state across a refresh. Saved by position, since not all have ids
  function setUpRememberedDetails() {
    const all = [...document.querySelectorAll("details:not(.download-more)")];
    if (!all.length) return;
    const key = "details:" + location.pathname;
    try {
      const saved = JSON.parse(sessionStorage.getItem(key));
      if (Array.isArray(saved) && saved.length === all.length) all.forEach((d, i) => (d.open = saved[i]));
    } catch {}
    for (const details of all) {
      details.addEventListener("toggle", () => {
        try {
          sessionStorage.setItem(key, JSON.stringify(all.map((d) => d.open)));
        } catch {}
      });
    }
  }

  // A link to a collapsed question (i.e. faq.html#rollback) opens it
  function setUpLinkedDetails() {
    function openLinked() {
      const target = location.hash && document.getElementById(location.hash.slice(1));
      if (!(target instanceof HTMLDetailsElement)) return;
      target.open = true;
      target.scrollIntoView();
    }
    window.addEventListener("hashchange", openLinked);
    openLinked();
  }

  renderHeader();
  renderFooter();
  renderGithubLinks();
  removeOnlineOnly();
  setUpDownloadDropdowns();
  setUpCopyButtons();
  renderStickyBar();
  renderItemStats();
  renderCardRarities();
  renderControls();
  setUpRarityTooltip();
  setUpRememberedDetails();
  setUpLinkedDetails();
})();
