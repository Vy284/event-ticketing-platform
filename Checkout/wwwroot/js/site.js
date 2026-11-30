(function () {
    const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? '';
    const loginUrl = () => '/Account/Login?returnUrl=' + encodeURIComponent(location.pathname + location.search);

    async function toggleLike(btn) {
        if (!window.TICKETLY || !window.TICKETLY.auth) { location.href = loginUrl(); return; }
        const id = btn.dataset.like;
        btn.disabled = true;
        try {
            const res = await fetch('/api/community/events/' + id + '/like', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token() }
            });
            if (res.status === 401) { location.href = loginUrl(); return; }
            if (res.status === 403) { alert('Chỉ tài khoản Client mới dùng được mục Yêu thích.'); return; }
            if (!res.ok) throw new Error();

            const data = await res.json();
            document.querySelectorAll('[data-like="' + id + '"]').forEach(b => b.classList.toggle('on', data.liked));
            document.querySelectorAll('[data-like-count="' + id + '"]').forEach(s => s.textContent = data.count);

            // Ở trang Yêu thích: bỏ tim thì thẻ biến mất
            if (!data.liked && document.querySelector('[data-favorites-page]')) {
                btn.closest('.ev-wrap')?.remove();
            }
        } catch {
            alert('Không thực hiện được, vui lòng thử lại.');
        } finally {
            btn.disabled = false;
        }
    }

    document.addEventListener('click', e => {
        const b = e.target.closest('[data-like]');
        if (b) { e.preventDefault(); toggleLike(b); }
    });
})();