// Builds the sidebar and prev/next links. Pages are opened from disk (file://) when bundled with the editors, so no fetch.
(function () {
  var groups = [
    {
      title: "Getting Started",
      pages: [
        { id: "index", path: "index.html", name: "Overview" },
        { id: "workspaces_and_exporting", path: "workspaces_and_exporting.html", name: "Workspaces and Exporting" },
        { id: "scripts", path: "scripts.html", name: "Scripts" }
      ]
    },
    {
      title: "Editors",
      pages: [
        { id: "map_editor", path: "map_editor.html", name: "Map Editor" },
        { id: "sprite_editor", path: "sprite_editor.html", name: "Sprite Editor" }
      ]
    },
    {
      title: "Mapmaking",
      pages: [
        { id: "tile_clumps", path: "mapmaking/tile_clumps.html", name: "Tile Clumps" },
        { id: "minimaps", path: "mapmaking/minimaps.html", name: "Minimaps" },
        { id: "drop_zones", path: "mapmaking/drop_zones.html", name: "Drop Zones" },
        { id: "nav_mesh", path: "mapmaking/nav_mesh.html", name: "Bot Nav Mesh" },
        { id: "music", path: "mapmaking/music.html", name: "Map Music" },
        { id: "map_sprites", path: "mapmaking/map_sprites.html", name: "Map Sprites" },
        { id: "tile_cleanup", path: "mapmaking/tile_cleanup.html", name: "Tileset Cleanup" },
        { id: "exporting_and_sharing", path: "mapmaking/exporting_and_sharing.html", name: "Exporting and Sharing" },
        { id: "guidelines_and_tips", path: "mapmaking/guidelines_and_tips.html", name: "Guidelines and Tips" }
      ]
    }
  ];

  var root = document.body.getAttribute("data-root") || "";
  var current = document.body.getAttribute("data-page");

  var sidebar = document.getElementById("sidebar");
  var html = '<a class="title" href="' + root + 'index.html">ZBR Editor Docs</a>';
  var flat = [];
  groups.forEach(function (group) {
    html += "<h2>" + group.title + "</h2><ul>";
    group.pages.forEach(function (page) {
      flat.push(page);
      var cls = page.id === current ? ' class="active"' : "";
      html += '<li><a href="' + root + page.path + '"' + cls + ">" + page.name + "</a></li>";
    });
    html += "</ul>";
  });
  sidebar.innerHTML = html;

  var index = flat.findIndex(function (page) { return page.id === current; });
  var content = document.querySelector(".content");
  if (index < 0 || !content) return;

  var pager = document.createElement("div");
  pager.className = "pager";
  var prev = flat[index - 1];
  var next = flat[index + 1];
  pager.innerHTML =
    (prev ? '<a href="' + root + prev.path + '">&larr; ' + prev.name + "</a>" : "<span></span>") +
    (next ? '<a href="' + root + next.path + '">' + next.name + " &rarr;</a>" : "<span></span>");
  content.appendChild(pager);
})();
