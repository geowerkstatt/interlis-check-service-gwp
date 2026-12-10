# Spec: Katalogdateien im ZIP-Upload

Bezug: geowerkstatt/interlis-check-service#390, verwandt mit #341
Stand: 2026-12-10, Entwurf zur Review

## Ziel

Ein ZIP-Upload darf neben Transferdateien (`.xtf`) auch Katalogdateien (`.xml`) enthalten, zum Beispiel Kataloge oder eine Organisationsliste. Die Daten referenzieren diese Objekte per `REFERENCE TO (EXTERNAL)` oder per EXTERNAL-Rolle. Die Validierung prüft die Referenzen tatsächlich und prüft auch die mitgelieferten Katalogdateien selbst.

Der Ablauf aus #341 (Import mehrerer Dateien nach GeoPackage, Export in eine Transferdatei, Validierung dieser Datei) bleibt bestehen. Uploads ohne Katalogdateien verhalten sich wie bisher.

## Warum Import und Export bleiben

ilivalidator prüft nur die erste Datei vollständig, weitere Dateien dienen als Nachschlagewerk. Der Import ins GeoPackage mit anschliessendem Export ist deshalb nötig, um

- mehrere Dateien zu einer zu kombinieren und
- INTERLIS-2.3-Daten in die Sprache des Grundmodells zu übersetzen.

Bei INTERLIS 2.4 entfällt die Übersetzung, die Kombination bleibt nötig.

## Erkenntnisse aus dem Spike

Getestet mit ili2gpkg 5.5.0 und ilivalidator 1.14.9, einem INTERLIS-2.4-Modell mit Katalog-Topics (Basis `CatalogueObjects_V2`) und einer realen Organisationsliste (rund 2700 Objekte). Der Ablauf von `GwpProcessor` wurde nachgestellt.

1. **Ein Basket wird über seine BID gefunden, unabhängig vom Dataset.** Ein Import mit `--update --dataset Data` aktualisiert einen bestehenden Basket mit gleicher BID auch dann, wenn dieser in einem anderen Dataset liegt (z. B. `Catalog` der Vorlage).
2. **`--update` ersetzt den Basket.** Die gelieferte Version gewinnt: geänderte Objekte werden überschrieben, neue ergänzt, fehlende gelöscht. Das entspricht dem Fall "neue Version eines Katalogs ersetzt die alte".
3. **Import-Konflikte werden nicht gemeldet.** Alle Importe enden mit Exit-Code 0, ohne Warnung.
4. **Die Reihenfolge ist entscheidend.** Werden Daten vor dem Katalog importiert, gehen die Referenzen verloren (`--skipReferenceErrors`). ilivalidator meldet dann "Attribute ... requires a value" oder "should associate 1 to 1 target objects (instead of 0)" statt "No object found".
5. **Ungültige Referenzen gehen auch bei richtiger Reihenfolge verloren.** Eine Referenz auf ein nicht vorhandenes Objekt wird beim Import auf leer gesetzt. Bei Pflichtreferenzen entsteht trotzdem ein Fehler (mit der Meldung aus Punkt 4), bei optionalen vermutlich keiner (nicht getestet).
6. **Katalogklassen ohne OID-Deklaration verlieren ihre TID im Export.** `CatalogueObjects_V2.Catalogues.Item` deklariert keine OID. ili2gpkg exportiert dann die interne `t_id` statt der gelieferten TID. Die Validierung bleibt konsistent, Fehlermeldungen nennen aber IDs, die in den Dateien der Nutzenden nicht vorkommen. `exportTid=true` im Metaconfig (Abschnitt `[ch.ehi.ili2db]`) behebt das.
7. **Gelieferte Liste und refdata vertragen sich nicht.** Liegt dieselbe Liste im Export und als refdata vor, meldet ilivalidator jedes Objekt als "OID already exists".
8. **Eine Lieferung mit anderer BID erzeugt Duplikate.** Die Objekte liegen dann doppelt im GeoPackage, und ilivalidator meldet "OID already exists". Der Fehler ist sichtbar, nicht still.

## Entscheide

- Alle Dateien aus dem ZIP werden wie heute ins Dataset `Data` importiert, **Katalogdateien (`.xml`) vor Transferdateien (`.xtf`)**.
- Eine neue Version eines Katalogs hat dieselbe BID und ersetzt die alte (Erkenntnis 1 und 2). Eine Voranalyse oder ein Filter findet nicht statt.
- Ob eine Liste aus der Vorlage aktualisiert und mitvalidiert wird, ist **Konfiguration des Profils**, nicht Code (siehe unten).
- `exportTid` wird **im Profil** konfiguriert, nicht im Code.

## Umsetzung im Code

Nur in `GwpProcessor`:

1. `.xml` in `allowedFileExtensionsForZippedFiles` aufnehmen.
2. Entpackte Dateien so sortieren, dass `.xml` vor `.xtf` importiert wird.
3. Entpackte `.xml` nicht unter der Endung `.xml` im Job-Verzeichnis liegen lassen. Sonst übergibt `Validator` sie zusätzlich an ilivalidator (`AdditionalCatalogueFilePaths`), und es entstehen doppelte OIDs (Erkenntnis 7). Vorschlag: beim Entpacken die Endung `.xtf` vergeben, der Dateiname ist ohnehin zufällig.

Unverändert bleiben Import-Parameter, Dataset `Data`, Export, Validierung, Log-Import und ZIP-Erstellung.

## Konfiguration im Profil (Hosting)

Wo die Vorlage-GeoPackage eine Liste hält, entscheidet über das Verhalten:

| | Liste in Dataset `Data` | Liste in Dataset `Catalog` |
|---|---|---|
| Einsatz | neue Profile | bestehende Profile (heute) |
| Gelieferte Liste mit gleicher BID | ersetzt die Liste der Vorlage | ersetzt sie im GeoPackage, wird aber nicht exportiert |
| Validierung der Liste | ja, als Teil des Exports | nein |
| Neue Objekte der Lieferung | werden aufgelöst | Fehler "No object found" |
| refdata im Metaconfig | darf **nicht** gesetzt sein | nötig (`ch.interlis.referenceData`) |

Für neue Profile zusätzlich:

- Liste beim Erstellen der Vorlage mit `--importBid --importTid` ins Dataset `Data` importieren.
- Metaconfig mit `exportTid=true` im Abschnitt `[ch.ehi.ili2db]`.

Kataloge ohne Standarddaten in der Vorlage brauchen keine Konfiguration. Sie kommen nur aus der Lieferung.

## Antworten auf die offenen Fragen aus #390

| Frage | Antwort |
|---|---|
| Werden Kataloge ins GeoPackage importiert? Reihenfolge, Dataset, Verhalten bei vorhandenen Objekten? | Ja, vor den Transferdateien, Dataset `Data`. Gleiche BID ersetzt den vorhandenen Basket. |
| Validieren oder nur als Referenz (`--refdata`)? | Validieren, als Teil des Exports. |
| Unterscheidung Transfer- und Katalogdatei? | Über die Endung: `.xml` ist Katalog, `.xtf` sind Daten. |
| Pflicht oder optional? Zentral im Repository? | Optional. Fehlt ein referenzierter Katalog, meldet die Validierung die Referenzen als Fehler. Zentrale Listen liegen in der Vorlage-GeoPackage des Profils. |
| Kataloge in QGIS- und ArcGIS-Projekten sichtbar? | Sie liegen im GeoPackage. Ob die Projekte sie als Layer zeigen, ist Sache der Profil-Konfiguration. |
| Einzelupload ohne ZIP? | Unverändert, nur eine `.xtf`. |

## Offene Punkte

- Kataloge, die als `.xtf` geliefert werden, fallen nicht unter die Regel "`.xml` zuerst". Vorschlag: Konvention "Kataloge immer als `.xml`" in der Hilfe dokumentieren.
- Verhalten bei ungültigen optionalen Referenzen (Erkenntnis 5) mit Testdaten prüfen.
- Erkenntnis 1 ist beobachtetes Verhalten von ili2gpkg 5.5.0, nicht dokumentiert. Ein Testfall sichert es ab.
- Realistische Testdaten (Daten und Kataloge) stehen noch aus.

## Akzeptanzkriterien

- [ ] `.xml` im ZIP wird akzeptiert und vor den `.xtf` importiert
- [ ] Entpackte Katalogdateien werden nicht zusätzlich als `.xml` an ilivalidator übergeben
- [ ] Testfall: Referenz auf ein fehlendes Katalogobjekt liefert einen Validierungsfehler
- [ ] Testfall: Fehler in einer mitgelieferten Katalogdatei wird gemeldet
- [ ] Testfall: Lieferung mit neuer Version einer Liste (gleiche BID, zusätzliches Objekt) löst Referenzen auf das neue Objekt auf, wenn die Liste der Vorlage in `Data` liegt
- [ ] Testfall: Upload ohne Katalogdateien verhält sich wie bisher (#341)
- [ ] Regressionstest mit einem bestehenden Profil (Liste in `Catalog`, refdata)
