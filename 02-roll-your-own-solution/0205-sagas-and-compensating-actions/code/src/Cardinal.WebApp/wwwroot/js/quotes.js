// Shows each quote as it arrives. The server doesn't send us the quotes: it tells us there's
// something new, and we ask for the list again. If we miss a message, the next one brings us up to
// date.
const quotes = document.getElementById("quotes");
const connection = new signalR.HubConnectionBuilder()
	.withUrl("/hubs/quotes")
	.withAutomaticReconnect()
	.build();

const refresh = async () => {
	const response = await fetch(quotes.dataset.listUrl, { cache: "no-store" });
	if (response.ok) quotes.innerHTML = await response.text();
};

// Quotes may have arrived before we were watching, so refresh once we are.
const watch = async () => {
	await connection.invoke("Watch", quotes.dataset.quoteRequestId);
	await refresh();
};

connection.on("QuotesChanged", refresh);
connection.onreconnected(watch);
connection.start().then(watch);
