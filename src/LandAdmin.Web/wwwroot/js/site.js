// Opens and closes the sidebar on small screens.
document.addEventListener('click', function (e) {
    var sidebar = document.getElementById('sidebar');
    if (!sidebar) return;
    if (e.target.closest('[data-toggle-sidebar]')) { sidebar.classList.toggle('show'); return; }
    if (sidebar.classList.contains('show') && !e.target.closest('#sidebar')) sidebar.classList.remove('show');
});
