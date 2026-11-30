document.addEventListener('click', async (e) => {
    const btn = e.target.closest('[data-download]');
    if (!btn) return;

    const wrap = btn.closest('.tickets');
    const code = btn.dataset.download;

    const img = new Image();
    img.src = '/api/tickets/' + code + '/qr';
    try { await img.decode(); } catch { alert('Không tải được mã QR.'); return; }

    const W = 600, H = 860;
    const c = document.createElement('canvas');
    c.width = W; c.height = H;
    const g = c.getContext('2d');

    g.fillStyle = '#fff'; g.fillRect(0, 0, W, H);
    const grad = g.createLinearGradient(0, 0, W, 0);
    grad.addColorStop(0, '#7c3aed'); grad.addColorStop(1, '#ec4899');
    g.fillStyle = grad; g.fillRect(0, 0, W, 150);

    g.fillStyle = '#fff';
    g.font = 'bold 30px sans-serif'; g.fillText(wrap.dataset.title, 30, 80, W - 60);
    g.font = '20px sans-serif'; g.fillText('Ticketly · Vé điện tử', 30, 118);

    g.drawImage(img, 90, 190, 420, 420);

    g.fillStyle = '#111'; g.font = 'bold 28px sans-serif';
    g.fillText(btn.dataset.type, 30, 672, W - 60);
    g.fillStyle = '#444'; g.font = '22px sans-serif';
    g.fillText(wrap.dataset.start, 30, 712, W - 60);
    g.fillText(wrap.dataset.location, 30, 746, W - 60);
    g.fillStyle = '#888'; g.font = '15px monospace';
    g.fillText(code, 30, 810, W - 60);

    const a = document.createElement('a');
    a.download = 've-' + code.slice(0, 8) + '.png';
    a.href = c.toDataURL('image/png');
    a.click();
});