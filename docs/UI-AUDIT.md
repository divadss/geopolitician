# Audit hráčského rozhraní Geopolitician

14. prosince 2026 · World 2000 · české rozhraní

## Stav po úpravách

| Oblast | Změna v rozhraní |
| --- | --- |
| Mapa | Předvolby a přepínače jsou společně ve Vrstvách mapy. U aktivních občanských událostí se rozlišuje stav na světě a ve výřezu. Volba Skrýt vrstvy vypíná překryvy a ponechává podklad a ukazatel. Nastavení se ukládá podle scénáře. |
| Vyhledávání | Rejstřík kombinuje původní názvy s českými jmény a rozlišuje druh místa. Pro nepřeložené místní názvy zůstává původní zápis. Dostupnost ukazatelů se řídí pravidly scénáře. |
| Území | Pět hlavních sekcí má stejné pořadí na telefonu i počítači. Území a obyvatelstvo je v Přehledu, veřejné finance a daně v Ekonomice, terminály v Dopravě. Při změně země zůstává otevřená dostupná sekce. Sbalení detailu na telefonu ponechá výběr i místo v obsahu. |
| Hodnoty | [Rozpočtové součty](../web/src/budget.ts) zahrnují investice, úroky a oba evropské toky. Přehled a žebříčky používají nominální HDP na obyvatele. U reálné mapové veličiny je vyznačen cenový základ. Výsledky vycházejí z údajů k datu pohledu. |
| Podrobnosti | Do jednotlivých částí Ekonomiky vedou odkazy. V Politice mají v regionu přednost místní údaje. Veřejná bezpečnost má vlastní období pro roční souhrn. Potraviny oddělují vnitrostátní přepravu od dovozu a vývozu. EU zůstává u příslušných zemí v Diplomacii a rozpočtu. |
| Události a srovnání | Události sdružují rychlé zprávy a filtry. Odtud lze přejít na vydání novin. Deník dál nabízí kroniku a srovnávání. Trvalé sledování na zařízení lze využít při výběru zemí pro srovnání. |
| Vzhled a účet | Světlé a tmavé plochy používají společné proměnné. [Formátování](../web/src/format.ts) reaguje na jazyk. Účet nabízí historii útrat i oprávněnou správu. Při pauze lze číst historii zásahů. |

### Politický atlas a čtení údajů

- **Vrstvy mapy → Předvolba mapy → Politický atlas** zapne sídla, zeměpisnou síť, řeky a jezera. Skryje značky armád i dopravy. Přepínače se ukládají pro každý scénář zvlášť. Dvojitý kroužek označuje [sídla vlád ve výchozím roce](../web/src/capital-places.ts), která obsahuje vrstva sídel. Značka nesleduje pozdější přesun vlády.
- **Přehled** umožňuje přepnout mezi stručným a podrobným výpisem. V části **Vývoj a světové pořadí** se změny vztahují k předchozímu měsíci a ke stejnému měsíci minulého roku. Chybí-li srovnatelná kladná základna, procentní změna se nezobrazí.
- **Ekonomika** uvádí hlavní částky ve zkráceném tvaru. Volba **Podrobné částky a přepočet na USD** vrátí číselný rozpis a pro jiné měny dolarový ekvivalent. **Žebříčky** mají jednotky v záhlaví. Kontinent, organizace a režim se vybírají přes **Další filtry**.
- Na počítači lze mezi uloženými stavy přecházet také posuvníkem. Na telefonu zůstává výběr data ve spodní liště. Prohlížení historie nemění hodiny světa. Pozastavit simulaci smí jen správce.
- Nový návštěvník začíná ve světlém motivu. Uložený tmavý motiv má přednost. Na telefonu se panel země otevře jen přes část mapy. Tažením za horní okraj lze panel zvětšit nebo zmenšit.

### Čitelnost barev sousedních států

[Test palety a rozložení](../web/tests/folio.spec.mjs) hledá společné úsečky ve všech prstencích výchozí politické mapy. Zahrnuje enklávy, například Vatikán. Po smíchání barev s podkladem kontroluje 315 dvojic. Pro běžný pohled vyžaduje vzdálenost v RGB alespoň 60 a ΔE76 alespoň 21. Pro modely protanopie a deuteranopie kontroluje ΔE76 alespoň 9. Tyto mezní hodnoty slouží ke kontrole změn palety. Výsledek závisí také na displeji, přiblížení a čitelnosti hranic. Test nehodnotí nové sousedy vzniklé v rozehrané hře.

Stejný test při šířkách 1440 a 390 px otevře Česko, porovná je s Japonskem a přepne do rozpočtu. [Test deníku](../web/tests/observer.spec.mjs) navíc kontroluje šířku porovnání při 320 px a práci s uloženými články.

### Opakovatelná kontrola

[Regresní testy rozhraní](../web/tests/ui-audit.spec.mjs) spouštějí v oddělené testovací databázi mobilní průchod Prahou a kontrolu českého rozpočtu po uzávěrce. V adresáři `web` je po sestavení serveru a webu lze spustit příkazem `npx playwright test ui-audit.spec.mjs`. Pokrývají také různé kombinace příspěvků a grantů a navigaci podle dostupnosti sekcí. Širší průchody jsou v testech [atlasu](../web/tests/atlas-tools.spec.mjs), [pozorovatele](../web/tests/observer.spec.mjs) a [hráče](../web/tests/player.spec.mjs).

## Kontrolní seznam

- Host v češtině najde Prahu přes obě jazykové varianty, otevře konkrétní region a pozná, která čísla platí za celý stát.
- Hráč si zapne občanské události bez záznamů, potom s aktivním případem. Dostane správný počet regionů i odkaz na případ. Po skrytí všech překryvů nezůstane žádná aktivní značka.
- Součet rozpočtu souhlasí u příjemce, plátce i země bez evropských toků. Volba měny změní pouze vyjádření částek. Každé pořadí odpovídá definici hodnoty v zemi.
- Přechod mezi dvěma státy v Energii zachová Energii. Návrat ze zprávy, srovnání nebo mapy zachová předchozí filtr. V archivu zůstane zřetelné datum a dostupné jsou jen již potvrzené údaje.
- Zkontrolovat hosta i správce, světlý a tmavý motiv, češtinu i angličtinu, 100 % a 125 %, krátkou i dlouhou historii. Ověřit klávesnicí, dotykem a čtečkou zvlášť.

## Čitelnost mapy při pohybu

- Popisky států a regionů zkoušejí sousední polohy a ustupují důležitějším názvům. Značky armád hledají místo mimo zobrazené názvy. Údaj za celý stát má kotvu na jeho území.
- Při oddálení se blízké skryté souhrny mohou spojit pod tlačítkem s počtem položek. Enter otevře seznam jednotlivých armád s vlastními počty lidí. Výběr slouží k prohlížení, pohyb jednotek dál řídí simulace.
- Linie kontaktu vzniká ze společných úseků hranic regionů s rozdílnou kontrolou. U boje v jediném regionu může značka uvést podíl kontroly. Šrafování zachycuje stav správy. Diagram neurčuje polohu uvnitř regionu.
- Bojové značky odlišují aktivní boje a zásahy z posledních tří herních dnů. U hlášení bez určení regionu se zobrazí stát. Pohyb respektuje pauzu, omezení animací v systému, úsporný režim a nastavení hry.
- Vrstvy dopravy a energetiky používají šířku podle skutečně přepraveného množství. Každý druh toku má vlastní maximum a odmocninovou stupnici. Modré čárkované spojnice ukazují vytíženost průmyslových zásilek u vybraných přístavů. Čára vyjadřuje vztah mezi koncovými body, průběh plavby po moři z ní nelze vyčíst.

Scénář v [map-overlays.spec.mjs](../web/tests/map-overlays.spec.mjs) vkládá do odpovědi testovací konflikt. Ověřuje navigaci klávesnicí, geometrii předanou rendereru, procentní údaj i vypínání vrstev.
