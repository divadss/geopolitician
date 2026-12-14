# Ostrovní státy a malé ostrovy ve World 2000

## Ústavní pravidla

[Přehled Andorry a Karibiku](../../data/research/inbox/m2-institutions-safety/andorra-caribbean-and-homicide-baselines-1999-2000/packet.json) a [tichomořské ústavy](../../data/research/inbox/m2-institutions-safety/pacific-constitutional-institutions-opening-2000/packet.json) vymezují délky mandátů a způsob vzniku vlády. V [kalendáři](../../data/catalogs/competitive-calendars.json) zůstávají doložené první termíny voleb. Nejvyšší běžná délka volebního období umožňuje pozdější předčasnou volbu podle politických podmínek.

| Země | Zapojené pravidlo |
| --- | --- |
| Antigua a Barbuda, Bahamy, Svatá Lucie, Svatý Vincenc a Grenadiny, Svatý Kryštof a Nevis | Nejvýše pět let. Premiéra jmenuje generální guvernér s ohledem na důvěru sněmovny. |
| Nauru | Nejvýše tři roky. Parlament volí prezidenta. |
| Tuvalu a Kiribati | Nejvýše čtyři roky. Na Tuvalu rozhoduje o premiérovi parlament. V Kiribati parlament nominuje kandidáty na prezidenta a rozhodují voliči. |
| Marshallovy ostrovy | Řádné volby ve čtvrtém roce. Prezidenta volí většina všech členů Nitijely. |
| Palau | Zvlášť se volí parlament a prezident. Oba kalendáře mají čtyřletý cyklus. |

Podrobnosti jmenování jsou v profilu institucí. Výběr premiéra nebo parlamentního prezidenta ve hře vychází z domácí politiky. Jednotlivé nominační kroky a přesné počty hlasů při vyslovení nedůvěry jsou zjednodušené. U Andorry a Federativních států Mikronésie již kalendář používal doložené délky mandátů.

### Palau

[Ústava z roku 1981 ve znění 1992, čl. VIII § 4 a IX § 2](https://www.constituteproject.org/constitution/Palau_1992) potvrzuje přímou volbu prezidenta a nejvýše dvě po sobě jdoucí období. [Belau National Museum](https://palaunationalmuseum.pw/presidents-exhibit/) dokládá obě období Kuniwa Nakamury. Druhé začalo v lednu 1997. První den měsíce je účetní odhad. Začátek výkonu funkce v roce 1993 zůstává v registru vedení.

Termíny z 5. listopadu 1996 a 7. listopadu 2000 jsou v uloženém kalendáři všeobecných voleb. [Záznam IPU](https://data.ipu.org/election-summary/HTML/2243_00.htm) uvádí 7. listopad v záhlaví i v přehledu výsledků, ale 11. listopad v popisu. Použit je 7. listopad, který odpovídá [prvnímu listopadovému úterý podle International IDEA](https://www.idea.int/answer/ans9376574681337). IPU dokládá předání úřadu 19. ledna 2001. Pro další cykly je tento lednový den odhad. Výsledek voleb určuje simulace. Nominace, primární volby a samostatná volba viceprezidenta zůstávají mimo tento kalendář.

## Měsíční evidence násilné kriminality

V [první dávce](../../data/research/inbox/m2-institutions-safety/andorra-caribbean-and-homicide-baselines-1999-2000/packet.json) je také 19 hodnot ukazatele WDI VC.IHR.PSRC.P5 podle UNODC. Měří počet obětí úmyslného zabití za rok na 100 000 obyvatel. Pro Brunej, Dominiku, Svatý Kryštof a Nevis, Svatou Lucii, palestinská území a Svatý Vincenc a Grenadiny je základem průměr let 1999 a 2000 se stejnou váhou obou let. Omezuje výkyvy u malých populací. Pro Lichtenštejnsko je doložen pouze rok 1999. Pro Antiguu a Barbudu, Bahamy, Belize, Grenadu, Kiribati a Tongu je k dispozici pouze rok 2000. Údaj za rok 2000 slouží k historické kalibraci. Výsledek vzniká při uzávěrce daného měsíce.

Simulace předpokládá jednu oběť na vybraný násilný skutek. Pravděpodobnost výběru je podíl výchozí míry obětí a odhadované míry všech násilných skutků. Samostatný náhodný výběr zachovává počty hlášení i případů předaných soudům. Úmrtí ze všech příčin už zahrnuje demografická bilance. U zemí bez podkladu zůstane počet obětí v měsíční evidenci neznámý.

## Klimatické náhrady

[Původní dávka](../../data/research/inbox/m3-physical/small-island-climate-and-land-cover-1999-2000/packet.json) odvodila ze srážek a teplot NASA POWER za roky 1981 až 2000 klimatickou třídu v okolí každého ze čtyř ostrovních bodů. Výpočet sucha používá pro ATC a PGA tropickou třídu Aw a Am, pro MEX+99? a VEN+99? suchou třídu BSh. Jde o jeden odhad u každého bodu. Jistota je střední u MEX+99? a nízká u ostatních. Doložené klasifikace povrchu mají přednost. Podíly souše u chybějících ostrovních buněk zůstaly prázdné, protože dostupné slovní popisy neposkytují plošné podíly.

Při opakovaném sestavení atlasu použije [generátor](../../scripts/prepare-physical-atlas-2000.mjs) [ostrovní odhady](../../scripts/island-climate-2000.mjs) jen tam, kde chybí základní klasifikace. Vrstva původního rastru zůstává zachována.
