// Applies the stored theme before the first paint (ADR-0011). Not a module, because a module runs after it.
// src/theme.ts writes the same key.
try {
  const theme = localStorage.getItem('veritier.theme');
  if (theme === 'light' || theme === 'dark') {
    document.documentElement.dataset.theme = theme;
  }
} catch {
  // Storage is blocked: the system's theme stays.
}
