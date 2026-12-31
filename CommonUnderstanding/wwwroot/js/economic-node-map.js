(() => {
    const container = document.getElementById('economic-node-map');
    if (!container || !globalThis.L) return;

    const status = document.getElementById('economic-node-map-status');
    container.hidden = false;
    const map = L.map(container, { scrollWheelZoom: false }).setView([56.1304, -106.3468], 4);
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        maxZoom: 18,
        attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
    }).on('tileerror', () => {
        status.textContent = 'Some map tiles could not load. Markers and the text location list are still available.';
        status.hidden = false;
    }).addTo(map);
    status.hidden = true;

    const markers = L.featureGroup().addTo(map);
    let focused;
    for (const place of document.querySelectorAll('[data-map-place]')) {
        const title = place.querySelector('h3').textContent;
        const popup = place.cloneNode(true);
        const links = [...popup.querySelectorAll('[data-node-slug]')];
        const marker = L.marker([Number(place.dataset.lat), Number(place.dataset.lng)], {
            title, alt: `${title}: ${links.length} planning examples`
        }).bindPopup(popup).addTo(markers);
        if (links.some(link => link.dataset.nodeSlug === container.dataset.focus)) focused = marker;
    }
    if (markers.getLayers().length) map.fitBounds(markers.getBounds(), { padding: [20, 20], maxZoom: 6 });
    if (focused) {
        map.setView(focused.getLatLng(), 8);
        focused.openPopup();
    }
})();
