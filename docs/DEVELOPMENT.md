# Rozvoj zemí ve World 2000

Po první měsíční uzávěrce najdete u vybrané země kartu **Rozvoj**. Při výběru regionu se první ukazatele vztahují k němu. Pod názvem země následuje národní přehled. **Žebříčky → Světové rekordy** uchovávají nejlepší dosažené hodnoty, držitele a datum. Starší uložené světy začnou záznamy sbírat při první nové uzávěrce. Při přehrávání historické řady se rekordy skrývají.

## Lidé a regiony

- **1–3.** Osmnáct pásem sahá od 0–4 do 85+ let. Každý měsíc přechází do dalšího pásma šedesátina skupiny. Model rozděluje úmrtí a migraci podle věku a srovná součet se skutečným počtem obyvatel v simulaci. Regionální porodnost ovlivňuje bydlení, vzdělání, urbanizace a místní ekonomika. Odchylky se váží počtem obyvatel. Doložené regionální míry mají ve výchozím roce přednost. Velikost domácnosti mění počet potřebných bytů.
- **4–6.** Diaspora vzniká z uskutečněných přesunů. Za návrat se počítá část opačného toku nejvýše do počtu dříve usazených krajanů. Bez uskutečněného stěhování nevzniká návrat. Kvalifikace mění nabídku práce a návrat části úspor se páruje při následující zahraniční uzávěrce. Jde o souhrnné počty bez osobních záznamů.
- **7–8.** Relativní chudoba používá hranici 60 % průměru prostřední příjmové pětiny. Mezi průměry skupin se interpoluje. Sousední pětiny si vyměňují stejný počet lidí s rozdílnými úsporami. Proto jsou celkové počty vzestupů a sestupů stejné. Výsledkem je změna rozdělení úspor při zachování jejich součtu.
- **9–10, 20.** Délka života je modelový ukazatel odvozený ze zdravotní péče, místní produkce na osobu, vzdělání, znečištění a výpadků. Cestovní ruch a stěhování přenášejí část zdravotní zátěže mezi regiony. Regionální rozdíly měří populačně vážená absolutní odchylka vyhlazeného logaritmu poměru místního a celostátního výkonu na osobu.
- **30.** Po vybraných záplavách, bouřích, sesuvech a zemětřeseních zůstává část kapacit mimo provoz. Obnova zohledňuje investice, dostupnou energii a rozvojové financování. Záznamy zachycují začátek i dokončení oprav.

## Výroba a zahraniční účty

- **11–12, 21–24.** Patnáct odvětví sdílí účetní výstup základních sektorů. Osm výrobních řetězců sleduje vstupy z domácí výroby a od dodavatelů podle uzavřených smluv. Kapacita dodavatele vstupuje se zpožděním jednoho měsíce. Těžba odečítá železnou rudu, měď, lithium, nikl, uran, zlato a vzácné zeminy ze zásob ložisek. Náklady rostou s vyčerpáním. Průzkum může zásoby doplnit. Dovoz je omezen celkovým přebytkem vývozců a dostupností vstupů. Bilance v tunách doplňuje existující peněžní obchod bez druhé fakturace. U jednotlivých nerostů se sleduje celková dovozní závislost. Model nerozlišuje původ každé tuny podle země.
- **14, 17, 19.** Investice se vážou na obchodní partnery, vzdělání, stabilitu, správu, reputaci a diasporu. Zahraniční finanční stres působí přes úvěrovou expozici a financování. Část zisku se může přesunout do jednoho ze šesti modelových finančních center. Odečtený a přijatý důchod se párují, dopad na daň ze zisku se projeví v dalším období.
- **50–51, 56.** Zahraniční kapitál, půjčky a granty posilují vliv partnera při vyjednávání. Poskytovatel vybírá při lednové uzávěrce jeden program pro vzdělávání nebo zdravotnictví. Granty běží nejvýše pět let. Úvěry se čerpají v prvních dvou letech a jistina se běžně splácí od 25. do 120. měsíce. Modelová sazba je 1,5 % ročně. Při platebních potížích se sleduje prodlení. Zahraniční účet rozlišuje běžný převod, úrok a pohyb jistiny. Závazek je vykázán v rozvojovém financování odděleně od státních dluhopisů. Částky v datech jsou v milionech USD.

## Politika a historie

- **46–48.** Následky recese, finanční tísně a nedostatku postupně slábnou. Regionální identita vychází také z místní podpory autonomie a ovlivňuje ústavní proces při zachování souhlasu jeho účastníků. U vnitřně obsazovaných funkcí v režimech s nízkou soutěží může před výměnou vedení probíhat tříměsíční soupeření skupin.
- **53–54.** Pověst se vyvíjí podle dohod, pomoci a prodlení. Členství v [EU](EU.md), EFTA, CEFTA, NAFTA, MERCOSUR, ASEAN a GCC se vyhodnocuje odděleně od historických seznamů. [Obchodní partneři](calibration/organizations.md) mohou sjednat novou regionální dohodu nebo rozšířit tu stávající. Dlouhodobá ztráta soudržnosti a odchody mohou vést k rozpadu. Odchod ruší odpovídající celní preference tam, kde existují. Samostatně se vyhodnocují vzniklá fóra spolupráce.
- **61.** Rekordy zahrnují populaci, meziroční růst a pokles reálného HDP, počet po sobě jdoucích měsíců s kladným meziročním růstem, meziroční inflaci a měsíční přírůstek podílu městského obyvatelstva. Meziroční rekord vyžaduje srovnatelnou historii.

## Historické vstupy a meze

[Eurostat demo_pjangroup](../data/research/inbox/m5-demography-migration/cze-deu-national-age-sex-fertility-mortality-1995-2005/packet.json) poskytuje pro Česko a Německo věkový profil k 1. lednu 2000. Ostatní země začínají rozdělením tří širších věkových kategorií. [Pilot BGS a USGS](../data/research/inbox/m5-strategic-resources/pilot-country-mineral-production-and-reserves-1999-2001/packet.json) pokrývá vybrané kombinace těžby a zásob Austrálie, Chile, Jihoafrické republiky, Norska a Saúdské Arábie. Rozhraní označuje původ každého doloženého vstupu zvlášť.

Ostatní nové koeficienty, výchozí objemy a rozdělení producentů jsou simulační odhady. Počáteční diaspora, rozvojové úvěry a investice se postupně tvoří z pozorovaných toků. Podrobnosti a chybějící údaje uvádí [evidence rešerše](../data/research/PROGRESS.tsv).

## Kontrola běhu

Testy v [WorldProgressTests](../tests/WorldSim.Tests/WorldProgressTests.cs) při třinácti uzávěrkách ověřují součet populace ve skupinách, bilance nerostů, změny zásob a párování financí. Samostatně vyvolávají výpadek mědi a dlouhodobý rozkol v EFTA.

V kontrolním běhu od 1. ledna 2000 do 1. února 2005 se v každé z 61 uzávěrek vyrovnaly zahraniční důchody, převody a čisté čerpání rozvojových úvěrů. Zůstatky věřitelů odpovídaly závazkům příjemců s tolerancí 0,00001 milionu USD. Ve snímku k 1. lednu 2005 dosahovala měsíční těžba mědi přibližně 90 % potřeby. Průměrná dostupná kapacita osmi řetězců přes všechny státy byla 96 %. Tento běh ověřuje vnitřní konzistenci. Přesnost dlouhodobého vývoje vůči historickým údajům vyžaduje samostatnou kalibraci.
