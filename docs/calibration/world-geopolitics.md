# Zahraniční politika a regionální napětí ve World 2000

Simulace vyhodnocuje všechny fungující vlády při otevření světa a vždy prvního dne v měsíci po změnách obranných dohod. Ve starších hrách se stav vytvoří při nejbližší měsíční uzávěrce. Bez výchozího záznamu se nevyhodnotí ztráta partnera ani základny. Po změně právního uspořádání se znovu sestaví seznam zemí a sousedů.

## Co ovlivňuje vlády

1. **Sféra vlivu.** Země může mít jednoho nejsilnějšího partnera nebo žádného. V úvahu připadají hospodářsky a vojensky silnější sousedé, velmoci a státy s místní základnou. Rozhodují vztahy, vzdálenost mezi hlavními populačními centry, programová blízkost, obranné dohody, základny a kontinuita. Hospodářství má při určení váhy státu podíl 70 %, aktivní vojsko 30 %. Partnerství samo nezakládá spojenecký závazek.
2. **Rozšíření aliance.** Soused reaguje na nový závazek vůči jeho soupeři. Reakce slábne během pěti let. Odchod příslušného člena nebo rozpuštění smlouvy ji ukončí. Výchozí členství nezakládá čerstvý šok.
3. **Územní spory.** Vedle výchozích zájmů se zohledňují dosud sporné státy, jednostranné zábory a po dobu 15 let také území odstoupená v míru po válce. Dobrovolné sjednocení ani sjednaná civilní správa tuto ztrátu nevytvářejí.
4. **Menšiny.** Jazyk a místní komunita se překrývají. Vliv nespokojenosti tlumí občanské svobody a decentralizace. Místní hnutí se dál řídí pravidly ročního ústavního přezkumu. V jednom vztahu se sleduje hlavní ohnisko.
5. **Podpora regionálních hnutí.** Při trvající kampani může soused podpořit hnutí u své hranice nebo v oblasti s historickou vazbou. Přístup může zajistit i základna přímo v regionu. Při souběhu vítězí jediná nabídka. Platba se přepočte kurzem dárce a odečte z hotovosti. Prostředky se jednou ročně promítnou do podpory a při povstání do kontroly území.
6. **Základny.** Počítá se přítomný personál v rámci platných dohod, stav zařízení a přístup k přístavu. Ztráta přístupu postupně doznívá. U Sevastopolu je pobřežní oddíl součástí výchozího počtu ruských vojáků.
7. **Politická orientace.** Zvlášť se vyhodnocuje ztráta vlivu, příklon souseda k soupeři a významná změna vládního programu. Dopad klesá o 9 % měsíčně bez nového impulsu.
8. **Hybridní konflikt.** Kombinace motivu, prostředků a regionálního napětí může vyvolat vlivovou kampaň. Rozdíl schopností služeb ovlivňuje účinek i odhalení. Kampaň může skončit bez otevřeného střetu. Od třetího měsíce zvyšuje šanci diplomatické krize. Další kroky používají stávající vyhodnocení mandátu, nákladů, jednání a odstrašení.
9. **Jednostranný zábor.** Po alespoň šesti měsících hybridního konfliktu musí mít hnutí nejméně dva roky, podporu 65 ze 100 a kontrolu 75 ze 100. Nutná je krize centrální vlády, přímý přístup a politická i vojenská způsobilost druhé strany. Existující válka, společná aliance, federace, obsazení nebo demilitarizace kroku brání. Nelze odebrat nejlidnatější ani poslední dostupný region. I při splnění podmínek má zábor jen 2% měsíční šanci. Přejde správa a účetnictví, původní suverenita zůstává sporná.
10. **Revizionismus.** Vychází z důrazu vládních stran na obranu a integraci, kontroly výkonné moci, civilní kontroly armády a ztráty území. Při změně vlády se každý měsíc zapracuje pětina rozdílu. Žádnému státu není trvale přiřazena role agresora.

## Historické podklady a meze

Výchozí vazby v `HistoricalInterest.World2000` jsou výběr pro základní scénář. Zahrnují vybrané části Evropy, Asie, Afriky a Ameriky. Skupiny regionů přibližují geografický rozsah sporů v rozlišení hry. Váhy a prahy jsou herní parametry. Neslouží k určení právního nároku ani k předpovědi skutečné války.

- [Ukrajinské sčítání 2001](https://2001.ukrcensus.gov.ua/eng/results/general/) poskytuje podklad pro zaokrouhlené národnostní a jazykové podíly čtyř regionů v blízkosti výchozího roku. Vztah k Rusku v roce 2000 začíná bez aktivního ruského nároku. Východiskem pro přítomnost v Sevastopolu je rusko-ukrajinská dohoda o statutu a podmínkách pobytu Černomořského loďstva z 28. května 1997. Početní stav oddílu a přezkumy smlouvy jsou modelové.
- Mezinárodní soudní dvůr vede spory [Guyana a Venezuela](https://www.icj-cij.org/case/171) a [Guatemala a Belize](https://www.icj-cij.org/case/177). Používá se historické územní pozadí, bez výsledků budoucích řízení.
- Další orientační podklady tvoří [historie mise OSN v Kašmíru](https://unmogip.unmissions.org/background), [historie mise na Kypru](https://unficyp.unmissions.org/background), regionální identita a historický katalog World 2000. Modelové váhy pro hraniční oblasti Indie a Číny, Ceutu, Melillu, Abcházii, Tchaj-wan a somálský region Etiopie vyjadřují relativní význam zájmu. Somálské kulturní podíly jsou hrubé aproximace.

## Ověření

Testy `WorldIntegrationTests.Geopolitics.cs` kombinují běžný svět s řízenými změnami aliancí, základen, občanských svobod, podpory hnutí a faktické správy. Při ověřování vzácného záboru je použit vybraný seed. Tříletá zkouška všech zemí používá výchozí seed 2000 a příkaz `audit-all data/scenarios/00-world.json 1096 2000`.

Kontrola k 1. lednu 2003 zahrnula 198 zemí a 3 470 regionů. Před započtením vzdálenosti bylo 122 zemí ve sféře USA. Vzdálenost sama snížila počet na 21, avšak potlačila také vazbu Palau a Mikronésie na USA. Po zohlednění fyzické přítomnosti personálu mají USA 23 partnerů, Čína 11 a Rusko 9. Celkem 70 zemí nemá jasně dominantního partnera. Vztah Ruska a Ukrajiny zůstal mírový. K závěrečnému datu nebyla aktivní žádná hybridní kampaň. Jde o kontrolu jednoho průběhu, četnost vzácných změn hranic vyžaduje delší sérii s různými seedy.
