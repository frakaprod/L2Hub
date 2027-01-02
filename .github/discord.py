# Annonce une version dans le salon Discord. L'adresse du webhook vient du secret DISCORD_WEBHOOK, jamais du depot.
import json, os, re, sys, urllib.error, urllib.request
hook, version, repo = os.environ.get("DISCORD_WEBHOOK", "").strip(), sys.argv[1], os.environ["GITHUB_REPOSITORY"]
if not hook:
    print("Secret DISCORD_WEBHOOK absent : pas d'annonce."); sys.exit(0)
notes = open("nouveautes.txt", encoding="utf-8").read().strip()
notes = "\n".join("• " + l[2:] if l.startswith("- ") else l for l in notes.splitlines())
page = f"https://github.com/{repo}/releases/tag/v{version}"
body = {
    "username": "L2 Hub", "avatar_url": f"https://raw.githubusercontent.com/{repo}/main/assets/emblem.png", "allowed_mentions": {"parse": []},
    "embeds": [{
        "title": f"L2 Hub {version} est disponible", "url": page, "color": 0xD4A856,
        "description": notes[:3500] + f"\n\n**Déjà installé ?** Ouvre L2 Hub, la mise à jour te sera proposée.\n**Première fois ?** [Télécharger l'installateur](https://github.com/{repo}/releases/download/v{version}/L2Hub-Setup.exe)",
    }],
}
note = os.environ.get("MESSAGE", "").strip()  # message libre, envoye a la main depuis l'onglet Actions
if note:
    body["embeds"] = [{"title": "L2 Hub", "url": f"https://github.com/{repo}", "color": 0xD4A856, "description": note[:3900]}]
poll = os.environ.get("SONDAGE", "").strip()  # une ligne pour la question, puis une par reponse : "emoji | texte"
if poll:
    q, *answers = [l.strip() for l in poll.splitlines() if l.strip()]
    def media(l):
        e, _, t = l.partition("|"); return {"poll_media": {"text": t.strip(), "emoji": {"name": e.strip()}}} if t else {"poll_media": {"text": l}}
    del body["embeds"]
    if note: body["content"] = note[:1900]
    body["poll"] = {"question": {"text": q[:300]}, "answers": [media(l) for l in answers[:10]], "duration": int(os.environ.get("HEURES") or 168), "allow_multiselect": False, "layout_type": 1}
hook = re.sub(r"/api/(v\d+/)?webhooks/", "/api/v10/webhooks/", hook.split("?")[0])  # sans numero de version, Discord ignore les sondages
def call(url, data=None, method="POST"):
    r = urllib.request.Request(url, data, {"Content-Type": "application/json", "User-Agent": "L2Hub-release (https://github.com/%s, 1.0)" % repo}, method=method)
    return urllib.request.urlopen(r, timeout=20)
try:
    with call(hook + "?wait=true", json.dumps(body).encode()) as r: made = json.loads(r.read() or b"{}")
    if poll and not made.get("poll"):
        if made.get("id"): call(f"{hook}/messages/{made['id']}", method="DELETE").close()  # ne pas laisser un message sans son sondage
        print("::warning::Discord a ignore le sondage, message retire"); sys.exit(1)
    print("Annonce envoyee," + (" sondage cree, %d reponses, fin %s" % (len(made["poll"]["answers"]), made["poll"].get("expiry")) if poll else " message cree"))
except urllib.error.HTTPError as e:
    print("::warning::Annonce Discord refusee :", e.code, e.read().decode("utf-8", "replace")[:600]); sys.exit(1)
except Exception as e:
    print("::warning::Annonce Discord non envoyee :", getattr(e, "code", type(e).__name__)); sys.exit(1)  # sans afficher l'adresse
