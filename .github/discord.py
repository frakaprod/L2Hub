# Annonce une version dans le salon Discord. L'adresse du webhook vient du secret DISCORD_WEBHOOK, jamais du depot.
import json, os, sys, urllib.request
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
req = urllib.request.Request(hook, json.dumps(body).encode(), {"Content-Type": "application/json", "User-Agent": "L2Hub-release (https://github.com/%s, 1.0)" % repo})
try:
    with urllib.request.urlopen(req, timeout=20) as r: print("Annonce envoyee,", r.status)
except Exception as e:
    print("::warning::Annonce Discord non envoyee :", getattr(e, "code", type(e).__name__)); sys.exit(1)  # sans afficher l'adresse
