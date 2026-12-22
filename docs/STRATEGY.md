# Strategie, provázanost a krize ve World 2000

Po uzavření měsíčních účtů se v `WorldEngine.CloseNationalPlans` aktualizuje přehled země. Nové hodnoty vstupují do rozhodování v následujícím období. Výpočet dodavatelských vazeb a soupeření používá předchozí stav partnerů, takže šok nepřeskočí několik zemí v jednom kroku. Údaje z nových záznamů lze u staršího uložení vynechat. Vzniknou při další uzávěrce. Neexistuje kalendář povinných výsledků ani povinný počet válek.

| Bod | Co simulace vyhodnocuje |
|---|---|
| 1 | Hlavní a podpůrný cíl ovlivňují pořadí opatření v národním plánu. Obvyklý horizont je deset let. |
| 2 | Roční přezkum porovnává výsledek s výchozí hodnotou. Tři neúspěchy dovolí změnu, dostatečný úspěch po pěti letech novou volbu. |
| 3 | Kvalita zpravodajství omezuje chybu při posouzení poměru sil před ultimátem. |
| 4 | Při výměně kabinetu pokračují cíle, smlouvy a investice. Změna hlavního cíle dočasně snižuje výkon podle rozpracovanosti reforem. |
| 5 | Program vládní strany a domácí zájmy rozhodují o politice prosazování vlivu, izolaci, obchodní orientaci či pragmatismu. |
| 6 | Dva nejsilnější partneři soutěží o vliv prostřednictvím investic, pomoci a obranných dohod. |
| 7 | Vnímané ohrožení soupeře posiluje vlastní pohotovost, využití obranného rozpočtu a podporu dodatečných výdajů. |
| 8 | Ve sporu lze požadovat ukončení mobilizace, dodržení dohody či obchodní ústupky. Během dvouměsíční lhůty lze požadavek stáhnout. |
| 9 | Nepřímá podpora zatěžuje provozní část rozpočtu sponzora a pomáhá připravenosti příjemce. Jde o souhrnnou vojenskou pomoc, ne o přesun jednotek. |
| 10 | Rozhodnutí v obranných radách, splnění závazků a reakce na odmítnutí ovlivňují důvěryhodnost. |
| 11 | Pro WTO, MMF a IBRD probíhá roční přezkum přihlášek, doporučení, přijetí, pozastavení, vyloučení a odchodu. Rozhodují instituce, otevřenost, partneři a reputace. Ostatní organizace si ponechávají vlastní pravidla. |
| 12 | Podmínky pomoci a obchodní dostupnost reagují na závislost. Nátlak může krátkodobě omezit energie, dohoda usnadní dodávky. |
| 13 | Výpadky dodávek a problémy podniků se přenášejí přes průmyslové objednávky do vývozní kapacity. |
| 14 | Zahraniční podíl vychází z přežívajících vstupních podílů a nových investic. Vliv vlastníků používá stejný základ jako vyplácené dividendy. |
| 15 | Pohledávky z rozvojových programů mají zrcadlový seznam závazků dlužníka v USD s dobou splatnosti, jistinou a prodlením. Účtují se jednou u programu. |
| 16 | Ztráty, zániky firem, dostupnost úvěru a možnost restrukturalizace ovlivňují další odchody, bankovní riziko a produkci. |
| 17 | Mzdový podíl na přidané hodnotě, dodávky, financování a škody upravují přesun kapacity v mezích skutečných investic. |
| 18 | Po šestiměsíčním ověření lze spolehlivou průmyslovou objednávku navázat na 36 měsíců. Dlouhodobá smlouva LNG závisí na domácí produkci, financování a důvěryhodnosti. |
| 19 | Korupce a výkon správy postupně mění objem neformální práce a výběr daní. |
| 20 | Koncentrace rizika během hypotečního růstu zvyšuje ztráty po obratu trhu. |
| 21 | Regionální identita reaguje na migraci, vzdělávání, rozdíly v příjmech a autonomii. |
| 22 | Hnutí má požadavek, podporu, organizační kapacitu a index schopnosti financování. Po odeznění potíží může zaniknout. |
| 23 | Ztráta kontroly oslabuje místní výběr daní a dodávky služeb a zhoršuje regionální napětí. |
| 24 | Vliv armády, firem, zaměstnanců, náboženských a místních zájmů se promítá do priorit a legislativy. |
| 25 | První společný legislativní balíček propojuje podporu rodin s rozpočtovým stropem. Vyžaduje koalici a finanční prostor i při hlasování. |
| 26 | Rezervy nejnižšího kvintilu, vzdělání, zaměstnanost a ceny bydlení ovlivňují přechody mezi kvintily včetně přesunu úspor. |
| 27 | Investice, kvalifikovaná migrace a obchod přenášejí znalosti podle vzdělání a kvalifikace pracovníků. |
| 28 | Závislost na dovážených technologiích zvyšuje citlivost produktivity na výpadky. |
| 29 | Historie v profilu zobrazuje rozklad nejsilnějšího tlaku. Jednotlivé příspěvky jsou body indexu. |
| 30 | Mapa a žebříčky ukazují současný stav a umožňují porovnání napříč zeměmi. |

Podrobnosti ovládání uvádí [průvodce atlasem](OBSERVER.md). Podniky a domácnosti jsou agregované po odvětvích a příjmových skupinách. Skóre měří projev daného tlaku, nelze z něj přímo odvozovat podíl na změně HDP. Kalibrace pracuje s pozorovanými souhrnnými výsledky. Pro interní indexy, jako je důvěryhodnost nebo síla hnutí, nejsou samostatné historické řady.

Výsledky deseti úplných běhů, srovnání s dřívější verzí a omezení měření jsou v [kalibrační zprávě](calibration/strategy/README.md).
