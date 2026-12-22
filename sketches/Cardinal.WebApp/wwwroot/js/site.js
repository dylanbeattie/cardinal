// Close the popout menu if the window grows past the nav breakpoint while it's open,
// such as when a phone is rotated. Matches $nav-breakpoint in Styles/_variables.scss.
matchMedia("(width >= 480px)").addEventListener("change", event => {
    if (event.matches) document.getElementById("nav-menu").hidePopover();
});
