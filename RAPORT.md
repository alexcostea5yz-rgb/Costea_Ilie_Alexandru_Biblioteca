## 1. Întrebarea

8. **Ce strategie de chunking e cea mai bună?**

Am folosit regulamentul oficial din arhiva de proiect și primele 30 de întrebări, în ordinea lor, din `eval_regulament.json`. Toate au o secțiune de referință. Am comparat C1 (`sectiuni`), C2 (`propozitii`) și C3 (`document`). Am păstrat același model `embeddinggemma` la 768 de dimensiuni, aceeași similaritate cosinus și aceeași colecție în memorie, construită de la zero pentru fiecare configurație. Am căutat doar în regulament. Evaluatorul nu generează răspunsuri cu un model de chat.

## 2. Rezultatele

Recall@k este proporția întrebărilor pentru care cel puțin unul dintre primele k fragmente acoperă secțiunea așteptată. Pentru comparația cu pagina „Întreabă”, am calculat și Recall@3 după aplicarea aceluiași prag de similaritate, **0,40**, tuturor celor trei configurații.

| Configurația | Rezultate |
|---|---|
| C1 · Secțiuni, referința | **13** fragmente, **307,7 caractere** în medie. Recall@1 **0,833 (25/30)**, Recall@3 **0,900 (27/30)**, Recall@5 **0,933 (28/30)**. Recall@3 cu prag **0,900 (27/30)**. Context mediu top-3 **943,1 caractere**. |
| C2 · Propoziții | **40** fragmente, **117,8 caractere** în medie. Recall@1 **0,800 (24/30)**, Recall@3 **0,867 (26/30)**, Recall@5 **0,900 (27/30)**. Recall@3 cu prag **0,867 (26/30)**. Context mediu top-3 **360,3 caractere**. |
| C3 · Document integral | **1** fragment, **4.012,0 caractere**. Recall@1, Recall@3 și Recall@5 **1,000 (30/30)**. Recall@3 cu prag **0,833 (25/30)**. Context mediu top-3 **4.012,0 caractere**. |

Lungimea include titlul și textul fragmentului. Contextul mediu top-3 însumează lungimile fragmentelor returnate înainte de prag, apoi face media pe 30 de întrebări. Pentru a reproduce valorile din consolă, rulez din rădăcina repository-ului:

```powershell
dotnet run --project Biblioteca/Biblioteca.csproj --no-launch-profile -- --Rag:EvaluateChunking=true --Rag:EmbeddingModel=embeddinggemma
```

La repetarea experimentului, toate cele 90 de poziții și scoruri și cele trei rezumate au coincis.

## 3. Concluzia și implementarea

- **Configurația aleasă** este **C1, `sectiuni`**. La pragul folosit de aplicație, a recuperat secțiunea corectă pentru **27 din 30** de întrebări, față de **26** pentru C2 și **25** pentru C3. C2 oferă fragmente mai scurte. C3 obține Recall maxim înainte de prag deoarece unicul fragment conține toate secțiunile, însă trimite întregul regulament și nu izolează secțiunea relevantă pentru citare.
- **Implementarea în aplicație** folosește implicit `sectiuni` în [DocumentIndex](Biblioteca/Rag/DocumentIndex.cs). Pagina **Admin → Index** (`/Admin`) afișează strategia efectivă, numărul de fragmente și lungimea lor medie din indexul construit la pornire. [Evaluatorul din consolă](Biblioteca/Rag/ChunkingExperiment.cs) folosește același [Chunker](Biblioteca/Rag/Chunker.cs) și aceeași căutare vectorială ca aplicația.

Recall măsoară dacă am recuperat secțiunea etichetată. O propoziție din secțiunea corectă poate omite chiar regula cerută, iar un fragment foarte lung poate include mult text irelevant. Scorurile nu măsoară corectitudinea răspunsului generat sau acceptarea întrebărilor în afara regulamentului. Rezultatele și alegerea se bazează pe acest regulament și pe cele 30 de întrebări oficiale.

## 4. Folosirea AI

- **Instrumente folosite** · OpenAI Codex pentru analiza cerințelor, implementare, verificări și redactare. Ollama cu `embeddinggemma` pentru vectorii folosiți în experiment.
- **Pașii la care am folosit AI** · Am folosit Codex pentru a extinde proiectul existent, a rula evaluatorul și a interpreta rezultatele. Cifrele din tabel provin din ieșirea programului executat local pe datele oficiale.
