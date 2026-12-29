// Asks the server once a second whether we've found the customer's car. When there's an answer,
// reloads the page to show it. If a check fails, we just try again: the lookup carries on without
// us.
const progress = document.getElementById("vehicle-lookup");

const check = async () => {
	try {
		const response = await fetch(progress.dataset.statusUrl, { cache: "no-store" });
		const finished = response.ok && (await response.json()).status !== "Pending";
		if (finished || response.status === 404) return location.reload();
	} catch(error) {
		// The server isn't answering.
		console.log(error);
	}
	setTimeout(check, 1000);
};

setTimeout(check, 1000);
