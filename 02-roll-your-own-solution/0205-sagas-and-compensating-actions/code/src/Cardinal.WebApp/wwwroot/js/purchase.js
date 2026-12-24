// Asks the server once a second how the purchase is going, and reloads the page when something
// changes.
const purchase = document.getElementById("purchase");

const check = async () => {
	try {
		const response = await fetch(purchase.dataset.stateUrl, { cache: "no-store" });
		if (response.ok) {
			const { state } = await response.json();
			if (state !== purchase.dataset.state) return location.reload();
		}
	} catch {
		// The server isn't answering.
	}
	setTimeout(check, 1000);
};

setTimeout(check, 1000);
