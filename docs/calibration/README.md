# Kalibrace World 2000

[Přenos hospodářských krizí ve 12 scénářích se dvěma semeny](economic-panel/README.md)

[Obchod se zbožím a službami ve třech světech a deseti krizích](trade-experiments.md)

Začni [kontrolou tří světů v letech 2000–2025](world-autonomy/README.md). Obsahuje příkazy k opakování, pokrytí zemí, odchylky a upozornění. Při porovnávání výsledků rozlišuj běžný režim `free` a pokusy s historickými řadami v režimu `historical`.

| Oblast | Metodika a vstupy |
| --- | --- |
| Svět a jednotlivé země | [Časové horizonty](horizons.md), [referenční řady](world-reference.csv), [pokrytí ukazatelů](world-domains.md) |
| Kontrola změn proti staršímu enginu | [Pětiletý běh všech zemí a jeho historické odchylky](world-regression.md) |
| Ekonomika | [Spotřeba a příjmy](world-living.md), [obchod](world-trade.md), [rezervy a produktivita](world-reserves-productivity.md) |
| Politika a území | [Režimy](world-regimes.md), [územní vývoj](world-territories.md), [mezinárodní krize](world-crises.md), [zpravodajské služby a politické násilí](intelligence.md) |
| Doprava | [Pozemní síť](pozemni-doprava-2000.md), [vodní cesty](waterways.md) |
| Konflikty | [Připravenost](war-readiness.md), [pozemní operace](campaign-model.md), [námořnictvo](naval-history.md), [letectvo](air-campaigns.md), [jaderná politika a munice](nuclear-policy.md) |

## Starší výsledky

Průběžná porovnání zemí za rok 2004, starší tabulky nasazení a ztrát, ekonomická porovnání a jednotlivé pokusy s parametry jsou v [archivní revizi 6003814](https://github.com/divadss/geopolitician/tree/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration). Odkazy v jednotlivých rozborech vedou přímo na tehdejší soubory. Máš-li lokálně historii Gitu, můžeš tabulku vypsat i bez přístupu k síti.

```sh
git show 600381482aaac974fa3010e969cc6d41f4711742:docs/calibration/world-optimizer-36-trials.csv > /tmp/trials.csv
```

Pracovní výstupy dalších běhů ukládej do `.local/`. V repozitáři ponech pozorování, parametry, srovnávací vstupy pro příkazy s `--baseline` a výsledky potřebné pro ověření aktuálních změn.
