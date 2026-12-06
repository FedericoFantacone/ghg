/* Shared small script for legal pages. */
document.querySelectorAll("#year").forEach((el) => {
  el.textContent = String(new Date().getFullYear());
});
