// Wide layouts hide the menu button and show the menu as a row of links. If the window grows that
// wide while the popout menu is open, such as when a phone is rotated, close the popout.
const menu = document.getElementById("nav-menu");
const menuButton = document.querySelector("[popovertarget=nav-menu]");

addEventListener("resize", () => {
	if (!menuButton.checkVisibility()) menu.hidePopover();
});
