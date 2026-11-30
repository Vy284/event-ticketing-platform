(function () {
    const list = document.getElementById('tt-list');
    const tpl = document.getElementById('tt-template');

    // Model binding danh sách cần tên TicketTypes[0].Name, TicketTypes[1].Name... liên tục
    function reindex() {
        const rows = [...list.querySelectorAll('.tt-row')];
        rows.forEach((row, i) => {
            row.querySelectorAll('[data-f]').forEach(inp => {
                inp.name = 'TicketTypes[' + i + '].' + inp.dataset.f;
            });
            row.querySelector('.tt-no').textContent = i + 1;
            row.querySelector('.tt-del').style.visibility = rows.length > 1 ? 'visible' : 'hidden';
        });
    }

    document.getElementById('add-tt').addEventListener('click', () => {
        list.appendChild(tpl.content.cloneNode(true));
        reindex();
    });

    list.addEventListener('click', e => {
        const del = e.target.closest('.tt-del');
        if (del) { del.closest('.tt-row').remove(); reindex(); }
    });

    const file = document.getElementById('BannerFile');
    const prev = document.getElementById('banner-preview');
    if (file && prev) {
        file.addEventListener('change', () => {
            const f = file.files[0];
            if (f) { prev.style.backgroundImage = "url('" + URL.createObjectURL(f) + "')"; prev.textContent = ''; }
        });
    }

    // Nếu form trống thì tự thêm 1 dòng
    if (list.querySelectorAll('.tt-row').length === 0) list.appendChild(tpl.content.cloneNode(true));
    reindex();
})();