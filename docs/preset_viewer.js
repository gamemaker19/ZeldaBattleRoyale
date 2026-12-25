// Preset viewer (presets.html): reads a preset file picked or dropped on the page and prints every setting in it.
// Runs entirely in the browser, so it works in the offline copy too. The tables below mirror the game's defaults
// (Items.cs, ItemRarityChart.cs, PickupRarityChart.cs, GameModeSettings.cs), so keep them in sync
(function () {
  const frequencyNames = {
    Off: "Off",
    VeryCommon: "Very Common",
    Common: "Common",
    Uncommon: "Uncommon",
    Rare: "Rare",
    VeryRare: "Very Rare",
    SpawnOnly: "Spawn Only",
  };
  const frequencyClasses = {
    VeryCommon: "rarity-very-common",
    Common: "rarity-common",
    Uncommon: "rarity-uncommon",
    Rare: "rarity-rare",
    VeryRare: "rarity-very-rare",
  };

  // Item Switch order: [item type, name, icon index in item_icons.png, default rarity]
  const items = [
    ["sword1", "Fighter's Sword", 0, "VeryCommon"],
    ["sword2", "Master Sword", 1, "Uncommon"],
    ["sword3", "Tempered Sword", 2, "Rare"],
    ["sword4", "Golden Sword", 3, "VeryRare"],
    ["shield1", "Fighter's Shield", 4, "VeryCommon"],
    ["shield2", "Magic Shield", 5, "Uncommon"],
    ["shield3", "Mirror Shield", 6, "VeryRare"],
    ["blueMail", "Blue Mail", 8, "Rare"],
    ["redMail", "Red Mail", 9, "VeryRare"],
    ["pegasusBoots", "Pegasus Boots", 17, "Rare"],
    ["greenPendant", "Pendant of Courage", 10, "Rare"],
    ["bluePendant", "Pendant of Wisdom", 11, "Rare"],
    ["redPendant", "Pendant of Power", 12, "VeryRare"],
    ["powerGlove", "Power Glove", 13, "VeryCommon"],
    ["titansMitt", "Titan's Mitt", 14, "Common"],
    ["flippers", "Flippers", 15, "Common"],
    ["moonPearl", "Moon Pearl", 16, "Rare"],
    ["bombs", "Bombs", 18, "Common"],
    ["superBomb", "Super Bomb", 19, "Rare"],
    ["hookshot", "Hookshot", 25, "Uncommon"],
    ["bow", "Bow", 20, "Common"],
    ["silverBow", "Silver Bow", 21, "Rare"],
    ["boomerang", "Boomerang", 23, "VeryCommon"],
    ["magicBoomerang", "Magic Boomerang", 24, "Uncommon"],
    ["firerod", "Fire Rod", 26, "Uncommon"],
    ["icerod", "Ice Rod", 27, "Uncommon"],
    ["hammer", "Hammer", 28, "Uncommon"],
    ["net", "Net", 29, "VeryCommon"],
    ["lamp", "Lamp", 30, "VeryCommon"],
    ["cape", "Cape", 33, "Uncommon"],
    ["caneOfSomaria", "Cane of Somaria", 31, "Uncommon"],
    ["caneOfBryana", "Cane of Bryana", 32, "VeryRare"],
    ["powder", "Magic Powder", 34, "Common"],
    ["mushroom", "Mushroom", 52, "VeryCommon"],
    ["ether", "Ether", 35, "Rare"],
    ["quake", "Quake", 36, "Rare"],
    ["bombos", "Bombos", 37, "VeryRare"],
    ["emptyBottle", "Empty Bottle", 38, "VeryCommon"],
    ["bottledFairy", "Bottled Fairy", 39, "VeryRare"],
    ["bottledBee", "Bottled Bee", 40, "Common"],
    ["bottledFish", "Bottled Fish", 54, "VeryCommon"],
    ["bottledCookedFish", "Bottled Fish (Cooked)", 55, "Common"],
    ["greenPotion", "Green Potion", 41, "Common"],
    ["redPotion", "Red Potion", 42, "Uncommon"],
    ["bluePotion", "Blue Potion", 43, "Rare"],
    ["flute", "Flute", 44, "VeryRare"],
    ["shovel", "Shovel", 45, "Common"],
    ["magicMirror", "Magic Mirror", 46, "Rare"],
    ["compass", "Compass", 51, "VeryCommon"],
    ["heartPiece", "Heart Piece", 47, "Common"],
    ["heartContainer", "Heart Container", 48, "VeryRare"],
    ["bookOfMudora", "Book of Mudora", 53, "Common"],
    ["redRupee", "Red Rupee", 49, "VeryCommon"],
    ["rupees50", "50 Rupees", 49, "Uncommon"],
    ["rupees100", "100 Rupees", 49, "VeryRare"],
    ["arrows10", "10 Arrows", 22, "VeryCommon"],
    ["arrows30", "30 Arrows", 22, "Uncommon"],
    ["triforce", "Triforce", 50, "Off"],
  ];
  const itemsByType = new Map(items.map((item) => [item[0], item]));
  const masterSwords = ["sword2", "sword3", "sword4"];

  // Pickup Switch order: [pickup type, name, default rarity]
  const pickups = [
    ["heart", "Hearts", "Common"],
    ["smallMagic", "Small Magic Jar", "Common"],
    ["largeMagic", "Large Magic Jar", "VeryRare"],
    ["fairy", "Fairies", "VeryRare"],
    ["bee", "Bees", "VeryRare"],
    ["arrows", "Arrows", "Common"],
    ["greenRupee", "Green Rupee", "VeryCommon"],
    ["blueRupee", "Blue Rupee", "Uncommon"],
    ["redRupee", "Red Rupee", "VeryRare"],
  ];

  const maxSpawnItems = 5;
  const clamp = (value, min, max) => Math.min(Math.max(value, min), max);
  const onOff = (value) => (value ? "On" : "Off");

  // Fills in what the file leaves out with the game's defaults, and clamps numbers the way the game does on load
  function readSettings(raw) {
    const s = raw && typeof raw === "object" ? raw : {};
    const startHearts = clamp(Number.isInteger(s.startHearts) ? s.startHearts : 3, 1, 10);
    return {
      moonPearlMode: s.moonPearlMode === true,
      stormConfigName: typeof s.stormConfigName === "string" && s.stormConfigName !== "" ? s.stormConfigName : "Default",
      stormStartCircle: Math.max(Number.isInteger(s.stormStartCircle) ? s.stormStartCircle : 1, 1),
      crystalDropRate: typeof s.crystalDropRate === "string" ? s.crystalDropRate : "Normal",
      pearlDropRate: s.pearlDropRate === "Low" || s.pearlDropRate === "High" ? s.pearlDropRate : "Normal",
      startPearlEnergy: snapStartPearlEnergy(Number.isInteger(s.startPearlEnergy) ? s.startPearlEnergy : 100),
      spawnItemMode: s.spawnItemMode === "PlayerChoice" || s.spawnItemMode === "Randomized" ? s.spawnItemMode : "Fixed",
      spawnItems: Array.isArray(s.spawnItems) ? s.spawnItems : [],
      maxChoiceItems: clamp(Number.isInteger(s.maxChoiceItems) ? s.maxChoiceItems : 1, 1, maxSpawnItems),
      rarityLimit: typeof s.rarityLimit === "string" ? s.rarityLimit : "None",
      startHearts,
      maxHearts: clamp(Number.isInteger(s.maxHearts) ? s.maxHearts : 10, startHearts, 10),
      spawnWithPassiveSlot: s.spawnWithPassiveSlot === true,
      respawnIfBotsRemain: s.respawnIfBotsRemain === true,
      limitOneTriforce: s.limitOneTriforce !== false,
      cameraZoom: snapCameraZoom(typeof s.cameraZoom === "number" ? s.cameraZoom : 1),
      allowCustomAspect: s.allowCustomAspect === true,
      monoSkin: s.monoSkin === true,
      disableRoll: s.disableRoll === true,
      disableBowCharge: s.disableBowCharge === true,
      masterSwordMode: s.masterSwordMode === "Randomized" || s.masterSwordMode === "Disabled" ? s.masterSwordMode : "Default",
      masterSwordUpgrade: s.masterSwordUpgrade === "Level2Only" || s.masterSwordUpgrade === "Disabled" ? s.masterSwordUpgrade : "Default",
      masterSwordUpgradeRate: s.masterSwordUpgradeRate === "Slow" || s.masterSwordUpgradeRate === "Fast" ? s.masterSwordUpgradeRate : "Normal",
      itemOverrides: toOverrideMap(s.itemFrequencyOverrides, "itemType"),
      pickupOverrides: toOverrideMap(s.pickupFrequencyOverrides, "pickupType"),
    };
  }

  function snapCameraZoom(zoom) {
    return [1, 1.5, 2].reduce((best, z) => Math.abs(z - zoom) < Math.abs(best - zoom) ? z : best);
  }

  function snapStartPearlEnergy(energy) {
    return clamp(Math.ceil(energy / 25 - 0.5) * 25, 50, 300);
  }

  function toOverrideMap(list, typeKey) {
    const map = new Map();
    if (!Array.isArray(list)) return map;
    for (const entry of list) {
      if (entry && frequencyNames[entry.frequency]) map.set(entry[typeKey], entry.frequency);
    }
    return map;
  }

  // Small DOM helper, so text from the file is only ever set as text
  function el(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  }

  // ---- Summary: what the page and the image both show ----
  // A section is { title, wide, stacked, rows: [[label, value]], slots, grid: [{ icon, name, frequency, muted }], notes }.
  // A row value is text, { frequency } or { slots }, where slots are 5 item types or empty
  function summarizeCustomSettings(preset) {
    const s = readSettings(preset.settings);

    const masterSwordRows = [["Master Sword Mode", s.masterSwordMode === "Default" ? "Singular" : s.masterSwordMode]];
    if (s.masterSwordMode === "Default") {
      masterSwordRows.push(["Master Sword Growth", s.masterSwordUpgrade === "Level2Only" ? "L2 Only" : s.masterSwordUpgrade]);
      if (s.masterSwordUpgrade !== "Disabled") masterSwordRows.push(["Master Sword Growth Rate", { Slow: "0.5x", Normal: "1x", Fast: "2x" }[s.masterSwordUpgradeRate]]);
    }

    const gameModeRows = [];
    gameModeRows.push(["Moon Pearl Mode", onOff(s.moonPearlMode)]);
    if (s.moonPearlMode) gameModeRows.push(["Pearl Drops", s.pearlDropRate]);
    if (s.moonPearlMode) gameModeRows.push(["Pearl Start Energy", `${s.startPearlEnergy}`]);
    if (!s.moonPearlMode) {
      gameModeRows.push(["Twilight Speed", s.stormConfigName]);
      gameModeRows.push(["Twilight Start Circle", `${s.stormStartCircle}`]);
      gameModeRows.push(["Crystal Drops", s.crystalDropRate]);
    }

    const spawnRows = [["Spawn Item Mode", s.spawnItemMode === "PlayerChoice" ? "Player Choice" : s.spawnItemMode]];
    if (s.spawnItemMode === "Fixed") {
      const slots = [];
      for (const spawnItem of s.spawnItems) {
        if (spawnItem && Number.isInteger(spawnItem.slot) && spawnItem.slot >= 0 && spawnItem.slot < maxSpawnItems) slots[spawnItem.slot] = spawnItem.itemType;
      }
      spawnRows.push(["Spawn Items", { slots }]);
    } else if (s.spawnItemMode === "PlayerChoice") {
      spawnRows.push(["Max Choice Items", `${s.maxChoiceItems}`]);
      spawnRows.push(["Choice Rarity Limit", s.rarityLimit === "None" ? "None" : { frequency: s.rarityLimit }]);
    } else if (s.spawnItemMode === "Randomized") {
      spawnRows.push(["Rarity Limit", s.rarityLimit === "None" ? "None" : { frequency: s.rarityLimit }]);
    }
    spawnRows.push(["Spawn Hearts", `${s.startHearts}`]);
    spawnRows.push(["Spawn Max Hearts", `${s.maxHearts}`]);
    spawnRows.push(["Spawn with Extra Slot", onOff(s.spawnWithPassiveSlot)]);

    const itemGrid = items.map(([itemType, name, iconIndex, defaultFrequency]) => {
      // The same items the game forces off: master swords unless randomized (the pedestal holds the sword, or it's disabled), the Moon Pearl in Moon Pearl Mode
      const forcedOff = (s.masterSwordMode !== "Randomized" && masterSwords.includes(itemType)) || (s.moonPearlMode && itemType === "moonPearl");
      const frequency = forcedOff ? "Off" : s.itemOverrides.get(itemType) ?? defaultFrequency;
      return { icon: iconIndex, name, frequency, muted: frequency === "Off" };
    });
    const notes = [];
    if (s.masterSwordMode === "Default") notes.push("Master Sword Mode is Singular, so the Master Sword waits in its pedestal and the master swords never turn up in chests or shops.");
    if (s.masterSwordMode === "Disabled") notes.push("Master Sword Mode is Disabled, so there are no master swords at all.");
    if (s.moonPearlMode) notes.push("The Moon Pearl is always off in Moon Pearl Mode.");

    return [
      { title: "Rolling", rows: [["Rolling", onOff(!s.disableRoll)]] },
      { title: "Game Mode Settings", rows: gameModeRows },
      { title: "Master Sword Settings", rows: masterSwordRows, stacked: true },
      { title: "Spawn Settings", rows: spawnRows },
      {
        title: "Bonus Settings",
        rows: [
          ["Respawn if Bots Remain", onOff(s.respawnIfBotsRemain)],
          ["Camera Size", `${s.cameraZoom}x`],
          ["Allow Widescreen", onOff(s.allowCustomAspect)],
          ["Mono-skin", onOff(s.monoSkin)],
          // Only shown in the game when the Triforce is on in the Item Switch or a fixed spawn item
          ...((s.itemOverrides.get("triforce") ?? "Off") !== "Off" || (s.spawnItemMode === "Fixed" && s.spawnItems.some((spawnItem) => spawnItem?.itemType === "triforce")) ? [["Limit One Triforce", onOff(s.limitOneTriforce)]] : []),
          ["Disable Bow Charge", onOff(s.disableBowCharge)],
        ],
      },
      { title: "Item Switch", wide: true, grid: itemGrid, notes },
      {
        title: "Pickup Switch",
        wide: true,
        grid: pickups.map(([pickupType, name, defaultFrequency]) => ({ name, frequency: s.pickupOverrides.get(pickupType) ?? defaultFrequency })),
      },
    ];
  }

  function summarize(preset) {
    const isCustomSettings = preset && typeof preset.settings === "object" && preset.settings !== null;
    if (!isCustomSettings && !(preset && Array.isArray(preset.items))) return null;
    return {
      isItems: !isCustomSettings,
      kind: isCustomSettings ? "Custom Settings Preset" : "Spawn Items Preset",
      name: typeof preset.name === "string" && preset.name.trim() !== "" ? preset.name.trim() : "Unnamed Preset",
      sections: isCustomSettings ? summarizeCustomSettings(preset) : [{ title: "Items", wide: true, slots: preset.items.slice(0, maxSpawnItems) }],
    };
  }

  // ---- Page ----
  function icon(index) {
    const span = el("span", "item-icon");
    span.style.setProperty("--i", index);
    span.setAttribute("aria-hidden", "true");
    return span;
  }

  function frequencyValue(frequency, muted) {
    const span = el("span", "preset-value", frequencyNames[frequency] ?? frequency);
    if (muted) span.classList.add("muted");
    else if (frequencyClasses[frequency]) span.classList.add(frequencyClasses[frequency]);
    return span;
  }

  // Numbered slots, with "Empty" for slots left open
  function slotList(slots) {
    const list = el("div", "preset-slots");
    for (let slot = 0; slot < maxSpawnItems; slot++) {
      const item = itemsByType.get(slots[slot]);
      const line = el("div", "preset-item");
      line.append(el("span", "preset-slot-number", `${slot + 1}`));
      if (!slots[slot]) line.append(el("span", "preset-icon-blank"), el("span", "preset-item-name muted", "Empty"));
      else line.append(item ? icon(item[2]) : el("span", "preset-icon-blank"), el("span", "preset-item-name", item ? item[1] : slots[slot]));
      list.append(line);
    }
    return list;
  }

  function renderValue(value) {
    if (typeof value === "string") return document.createTextNode(value);
    if (value.slots) return slotList(value.slots);
    return frequencyValue(value.frequency);
  }

  function renderSection(section) {
    const wrap = el("section", section.wide ? "preset-section wide" : "preset-section");
    wrap.append(el("h3", "", section.title));
    if (section.rows?.length) {
      const dl = el("dl", "item-stats preset-rows");
      for (const [label, value] of section.rows) {
        const row = el("div");
        const dd = el("dd");
        dd.append(renderValue(value));
        row.append(el("dt", "", label), dd);
        dl.append(row);
      }
      wrap.append(dl);
    }
    if (section.slots) wrap.append(slotList(section.slots));
    if (section.grid) {
      const grid = el("div", "preset-items");
      for (const entry of section.grid) {
        const line = el("div", "preset-item");
        if (entry.icon !== undefined) line.append(icon(entry.icon));
        line.append(el("span", "preset-item-name", entry.name), frequencyValue(entry.frequency, entry.muted));
        grid.append(line);
      }
      wrap.append(grid);
    }
    for (const note of section.notes ?? []) wrap.append(el("p", "preset-footnote", note));
    return wrap;
  }

  function renderCard(summary) {
    const card = el("div", summary.isItems ? "panel preset-card narrow" : "panel preset-card");
    const header = el("div", "preset-header");
    header.append(el("span", "preset-kind", summary.kind), el("h2", "", summary.name));
    card.append(header, ...summary.sections.map(renderSection));
    return card;
  }

  // ---- Image: the summary drawn on a canvas, laid out like the page, to download as a PNG ----
  const imageScale = 2;
  const titleFont = "zelda_font, Georgia, serif";
  const bodyFont = "Georgia, 'Times New Roman', serif";
  const imagePad = 36;
  const columnGap = 32;
  const rowHeight = 30;
  const slotRowHeight = 30;
  const gridGap = 24;
  const gridMinCellWidth = 230;
  const iconSize = 24;
  // A copy of item_icons.png, since a canvas that draws an image from disk can't be saved in the offline copy
  const iconStrip = new Image();

  // Colors come from styles.css, so the image matches the page
  function readColors() {
    const root = getComputedStyle(document.documentElement);
    const variable = (name) => root.getPropertyValue(name).trim();
    const rarity = {};
    for (const [frequency, className] of Object.entries(frequencyClasses)) {
      const probe = el("span", className);
      document.body.append(probe);
      rarity[frequency] = getComputedStyle(probe).color;
      probe.remove();
    }
    return {
      gold: variable("--gold"),
      goldLight: variable("--gold-light"),
      goldDark: variable("--gold-dark"),
      text: variable("--text"),
      muted: variable("--muted"),
      background: "#081028",
      line: "rgba(138, 100, 16, 0.5)",
      faintLine: "rgba(138, 100, 16, 0.3)",
      rarity,
    };
  }

  // maxWidth squeezes text that would overflow its space rather than letting it run into the next column
  function drawText(ctx, text, x, y, font, color, align = "left", maxWidth = undefined, spacing = "0px") {
    ctx.font = font;
    ctx.fillStyle = color;
    ctx.textAlign = align;
    ctx.letterSpacing = spacing;
    ctx.fillText(text, x, y, maxWidth);
    ctx.letterSpacing = "0px";
  }

  // The title font's 2px drop shadow, like the headings on the page
  function drawShadowText(ctx, text, x, y, font, color, shadow, align, maxWidth) {
    drawText(ctx, text, x + 2, y + 2, font, shadow, align, maxWidth, "1px");
    drawText(ctx, text, x, y, font, color, align, maxWidth, "1px");
  }

  function drawLine(ctx, x, y, width, thickness, color) {
    ctx.fillStyle = color;
    ctx.fillRect(x, y, width, thickness);
  }

  function drawIcon(ctx, index, x, y) {
    ctx.drawImage(iconStrip, index * 16, 0, 16, 16, x, y, iconSize, iconSize);
  }

  // Wraps text to the width, returning the y below it
  function drawWrapped(ctx, text, x, y, width, font, color, lineHeight) {
    ctx.font = font;
    let line = "";
    for (const word of text.split(" ")) {
      const next = line ? line + " " + word : word;
      if (line && ctx.measureText(next).width > width) {
        drawText(ctx, line, x, y, font, color);
        line = word;
        y += lineHeight;
      } else {
        line = next;
      }
    }
    if (line) drawText(ctx, line, x, y, font, color);
    return y + lineHeight;
  }

  function drawSlots(ctx, slots, x, y, width, colors) {
    for (let slot = 0; slot < maxSpawnItems; slot++) {
      const top = y + slot * slotRowHeight;
      drawText(ctx, `${slot + 1}`, x, top + 21, `14px ${titleFont}`, colors.goldLight);
      const item = itemsByType.get(slots[slot]);
      if (item) drawIcon(ctx, item[2], x + 18, top + 3);
      const name = !slots[slot] ? "Empty" : item ? item[1] : slots[slot];
      drawText(ctx, name, x + 18 + iconSize + 8, top + 20, `15px ${bodyFont}`, slots[slot] ? colors.text : colors.muted, "left", width - 50);
      if (slot < maxSpawnItems - 1) drawLine(ctx, x, top + slotRowHeight, width, 1, colors.faintLine);
    }
    return y + maxSpawnItems * slotRowHeight;
  }

  function drawFrequency(ctx, frequency, muted, x, y, align, colors) {
    const color = muted ? colors.muted : colors.rarity[frequency] ?? colors.text;
    drawText(ctx, frequencyNames[frequency] ?? frequency, x, y, `15px ${bodyFont}`, color, align);
  }

  // Returns the y below the section
  function drawSection(ctx, section, x, y, width, colors) {
    y += 18;
    drawShadowText(ctx, section.title, x, y + 22, `24px ${titleFont}`, colors.goldLight, colors.goldDark, "left", width);
    y += 32;
    drawLine(ctx, x, y, width, 2, colors.goldDark);
    y += 10;

    if (section.rows?.length) {
      const labelFont = `13px ${bodyFont}`;
      ctx.font = labelFont;
      ctx.letterSpacing = "1px";
      const labelWidth = Math.max(...section.rows.map(([label]) => ctx.measureText(label.toUpperCase()).width)) + 18;
      ctx.letterSpacing = "0px";
      for (const [label, value] of section.rows) {
        const height = value.slots ? maxSpawnItems * slotRowHeight : rowHeight;
        drawText(ctx, label.toUpperCase(), x, y + height / 2 + 5, labelFont, colors.goldLight, "left", labelWidth - 8, "1px");
        const valueX = x + labelWidth;
        if (value.slots) drawSlots(ctx, value.slots, valueX, y, width - labelWidth, colors);
        else if (typeof value === "string") drawText(ctx, value, valueX, y + height / 2 + 6, `16px ${bodyFont}`, colors.text, "left", width - labelWidth);
        else drawFrequency(ctx, value.frequency, false, valueX, y + height / 2 + 6, "left", colors);
        y += height;
        drawLine(ctx, x, y, width, 1, colors.line);
      }
      y += 12;
    }

    if (section.slots) y = drawSlots(ctx, section.slots, x, y, width, colors);

    if (section.grid) {
      const columns = Math.max(1, Math.floor((width + gridGap) / (gridMinCellWidth + gridGap)));
      const cellWidth = (width - gridGap * (columns - 1)) / columns;
      section.grid.forEach((entry, i) => {
        const cellX = x + (i % columns) * (cellWidth + gridGap);
        const top = y + Math.floor(i / columns) * rowHeight;
        let nameX = cellX;
        if (entry.icon !== undefined) {
          drawIcon(ctx, entry.icon, cellX, top + 3);
          nameX += iconSize + 8;
        }
        ctx.font = `15px ${bodyFont}`;
        const valueWidth = ctx.measureText(frequencyNames[entry.frequency] ?? entry.frequency).width;
        drawText(ctx, entry.name, nameX, top + 20, `15px ${bodyFont}`, colors.text, "left", cellX + cellWidth - valueWidth - 8 - nameX);
        drawFrequency(ctx, entry.frequency, entry.muted, cellX + cellWidth, top + 20, "right", colors);
        drawLine(ctx, cellX, top + rowHeight, cellWidth, 1, colors.faintLine);
      });
      y += Math.ceil(section.grid.length / columns) * rowHeight;
    }

    for (const note of section.notes ?? []) y = drawWrapped(ctx, note, x, y + 22, width, `italic 14px ${bodyFont}`, colors.muted, 20) - 14;
    return y;
  }

  // Draws the card's contents and returns the height they need
  function drawSummary(ctx, summary, width, colors) {
    let y = imagePad;
    drawText(ctx, summary.kind.toUpperCase(), width / 2, y + 12, `13px ${bodyFont}`, colors.muted, "center", undefined, "1px");
    y += 22;
    drawShadowText(ctx, summary.name, width / 2, y + 32, `34px ${titleFont}`, colors.goldLight, colors.goldDark, "center", width - imagePad * 2);
    y += 44;

    // A stacked section goes below the one before it, in the same column
    const columns = [];
    for (const section of summary.sections.filter((section) => !section.wide)) {
      if (section.stacked && columns.length) columns[columns.length - 1].push(section);
      else columns.push([section]);
    }
    if (columns.length) {
      const columnWidth = (width - imagePad * 2 - columnGap * (columns.length - 1)) / columns.length;
      y = Math.max(...columns.map((stack, i) => stack.reduce((top, section) => drawSection(ctx, section, imagePad + i * (columnWidth + columnGap), top, columnWidth, colors), y)));
    }
    for (const section of summary.sections.filter((section) => section.wide)) y = drawSection(ctx, section, imagePad, y, width - imagePad * 2, colors);
    return y + imagePad;
  }

  // The panel's gold border, with the thin black outline around it
  function drawFrame(ctx, width, height, colors) {
    ctx.fillStyle = "#000";
    ctx.fillRect(0, 0, width, height);
    ctx.fillStyle = colors.gold;
    ctx.fillRect(2, 2, width - 4, height - 4);
    ctx.fillStyle = colors.background;
    ctx.fillRect(8, 8, width - 16, height - 16);
  }

  function imageFileName(name) {
    const safe = name.replace(/[^A-Za-z0-9 _-]+/g, "").trim().replace(/\s+/g, "_");
    return (safe || "preset") + ".png";
  }

  async function downloadImage(summary) {
    if (!iconStrip.src) iconStrip.src = iconStripDataUrl;
    await Promise.all([document.fonts.load(`24px zelda_font`), iconStrip.decode()]);
    const colors = readColors();
    const width = summary.isItems ? 480 : 1180;
    // A first pass on a scratch canvas finds the height, then the real one is drawn to fit
    const height = Math.ceil(drawSummary(document.createElement("canvas").getContext("2d"), summary, width, colors));
    const canvas = document.createElement("canvas");
    canvas.width = width * imageScale;
    canvas.height = height * imageScale;
    const ctx = canvas.getContext("2d");
    ctx.scale(imageScale, imageScale);
    ctx.imageSmoothingEnabled = false;
    drawFrame(ctx, width, height, colors);
    drawSummary(ctx, summary, width, colors);
    const blob = await new Promise((resolve) => canvas.toBlob(resolve, "image/png"));
    if (!blob) throw new Error("No image");
    const link = document.createElement("a");
    link.href = URL.createObjectURL(blob);
    link.download = imageFileName(summary.name);
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
  }

  // ---- Loading a file ----
  const status = document.getElementById("preset-status");
  const output = document.getElementById("preset-output");

  function showError(message) {
    output.replaceChildren();
    status.textContent = message;
    status.classList.add("error");
  }

  function show(fileName, text) {
    let preset;
    try {
      preset = JSON.parse(text);
    } catch {
      showError(`${fileName} isn't a preset file: it couldn't be read as JSON.`);
      return;
    }
    const summary = summarize(preset);
    if (!summary) {
      showError(`${fileName} isn't a preset file. Pick one from the custom_settings or items folder inside presets.`);
      return;
    }

    status.textContent = "";
    status.classList.remove("error");
    const actions = el("div", "preset-actions");
    const button = el("button", "button", "Download Image");
    button.type = "button";
    button.addEventListener("click", () => {
      downloadImage(summary).catch(() => {
        status.textContent = "The image couldn't be made. Try a screenshot instead.";
        status.classList.add("error");
      });
    });
    actions.append(button);
    output.replaceChildren(actions, renderCard(summary));
  }

  function readFile(file) {
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => show(file.name, reader.result);
    reader.onerror = () => showError(`${file.name} couldn't be opened.`);
    reader.readAsText(file);
  }

  const input = document.getElementById("preset-file");
  input.addEventListener("change", () => {
    readFile(input.files[0]);
    // So picking the same file again (i.e. after editing it in the game) still reloads it
    input.value = "";
  });

  const drop = document.getElementById("preset-drop");
  drop.addEventListener("dragover", (e) => {
    e.preventDefault();
    drop.classList.add("dragging");
  });
  drop.addEventListener("dragleave", () => drop.classList.remove("dragging"));
  drop.addEventListener("drop", (e) => {
    e.preventDefault();
    drop.classList.remove("dragging");
    readFile(e.dataTransfer.files[0]);
  });

  // item_icons.png, embedded (see iconStrip). Update it along with the image
  const iconStripDataUrl = "data:image/png;base64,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";
})();
