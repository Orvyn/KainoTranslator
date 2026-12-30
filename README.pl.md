# KainoTranslator 3.0

[English](README.md) · [Русский](README.ru.md) · [日本語](README.ja.md) · [Deutsch](README.de.md) · **Polski**

KainoTranslator rozpoznaje tekst w grach i innych aplikacjach Windows. Tłumaczenie pojawia się w osobnym oknie lub na oryginalnym tekście. Interfejs jest dostępny po angielsku i rosyjsku. Poniżej używamy nazw z angielskiej wersji programu.

## Szybki start

Windows 10 (1809+) / Windows 11 · x64 · [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0)

1. Rozpakuj całe archiwum Win64 i uruchom `KainoTranslator.exe`. Kliknij dwukrotnie ikonę w obszarze powiadomień, aby otworzyć ustawienia.
2. Na karcie „Translation” wybierz język źródłowy, język docelowy i usługę. Zainstaluj składnik rozpoznawania tekstu systemu Windows dla języka źródłowego. Zapisz ustawienia.
3. Uruchom grę w oknie lub w trybie bez ramek. Naciśnij `Ctrl+Shift+A` i zaznacz tekst myszą.

> **Domyślnie po zaznaczeniu głównego obszaru program rozpoczyna tłumaczenie i wysyła rozpoznany tekst do Google. Aby temu zapobiec, przed zaznaczeniem obszaru wybierz inną usługę lub wyłącz automatyczne rozpoczynanie tłumaczenia i zapisz ustawienia.**

| ⌨ | Domyślne skróty klawiszowe |
| --- | --- |
| `Ctrl+Shift+O` | Otwórz ustawienia |
| `Ctrl+Shift+A` | Zaznacz główny obszar |
| `Ctrl+Shift+S` | Włącz lub zatrzymaj tłumaczenie ciągłe |
| `Ctrl+Shift+D` | Przetłumacz zaznaczenie jednorazowo |
| `Ctrl+Shift+R` | Ponownie rozpoznaj i przetłumacz bieżący obszar |
| `F8` | Przytrzymaj, aby wyświetlić oryginał |
| `Space` | Zamknij tłumaczenie jednorazowe |

Na karcie „Hotkeys” możesz przypisać skrót do historii i wybrać sposób uruchamiania tłumaczenia pod kursorem. Domyślnie obie funkcje nie mają przypisanych klawiszy. Do dwóch ostatnich czynności w tabeli przypisz po jednym klawiszu. Gra również reaguje na te naciśnięcia. Backspace usuwa przypisanie. Na karcie „Appearance” możesz wyłączyć zamykanie tłumaczenia kliknięciem lub klawiszem.

## Profile gier i obszary przechwytywania

Na karcie „Game” utwórz profil i użyj przycisku „Choose window”, aby powiązać go z procesem gry. Zapisz i zamknij ustawienia, aby korzystać z automatycznej zmiany profili. Gdy okno gry przestaje być aktywne, program wstrzymuje ciągłe przechwytywanie. Zmiana profilu nie uruchamia wyłączonego tłumaczenia.

Oprócz głównego obszaru możesz zaznaczyć imię postaci i maksymalnie siedem dodatkowych obszarów. „Check text” pokazuje wynik rozpoznawania bez wysyłania tekstu do tłumaczenia. Profil przechowuje obszary, języki, wygląd, opis gry, glosariusz i poprawki OCR. Wybór silników i dane logowania są wspólne dla wszystkich profili.

## Rozpoznawanie tekstu

- **Windows OCR** — automatycznie wykrywa blok tekstu najbliżej kursora. Jeśli brakuje języka, sprawdź jego opcje w ustawieniach systemu Windows.
- **Tesseract** — umieść [pliki językowe](https://github.com/tesseract-ocr/tessdata_fast) w folderze `tessdata` obok pliku wykonywalnego.
- **EasyOCR** — wykonaj polecenie `python -m pip install easyocr` i wybierz ten sam interpreter Pythona na karcie „Other”. Przy pierwszym uruchomieniu program może pobrać modele. W przypadku EasyOCR i Tesseract szerokość i wysokość obszaru pod kursorem ustawisz na karcie „Game”.

## Tłumaczenie i glosariusz

Google domyślnie działa bez klucza. DeepL wymaga klucza API, Yandex klucza i identyfikatora folderu, a Papago identyfikatora klienta i tajnego klucza. Dla usług zgodnych z OpenAI wybierz model. Serwery zewnętrzne wymagają HTTPS. Przykładowy adres lokalny to `http://localhost:1234/v1`. Każdy nowy blok tekstu może wiązać się z osobną opłatą.

Na karcie „Glossary” każdy termin źródłowy powinien występować tylko raz. Pozostaw puste pole tłumaczenia, aby zachować oryginalną pisownię. W uwagach możesz podać wskazówki dla AI. Po włączeniu historii model otrzymuje do trzech poprzednich wypowiedzi. Eksport do JSON obejmuje tylko terminy i uwagi. Import tworzy nowy profil.

## Wygląd

Na karcie „Appearance” wybierz osobne okno i włącz podgląd, aby sprawdzić wygląd bez połączenia z siecią. Imię postaci ma osobny kolor (domyślnie `#FFD166`). Obrys lub cień obejmuje zarówno imię, jak i wypowiedź.

Wyświetlanie tłumaczenia na oryginale wymaga Windows OCR i możliwości wykluczenia okna tłumaczenia z przechwytywania. W razie potrzeby program wyświetli panel. Jeśli obraz jest czarny, przełącz grę w tryb okienkowy.

## Historia

Otwórz historię z menu ikony w obszarze powiadomień. Program przechowuje w pamięci 50 ostatnich wyników. Ponowne tłumaczenie korzysta z zapisanego oryginału. Zamknij ustawienia, aby zapisać poprawkę OCR dla dokładnego dopasowania lub dodać termin. Wyczyszczenie historii usuwa też kontekst AI.

## Aktualizacja

Zamknij starą wersję z menu ikony w obszarze powiadomień i zachowaj kopię folderu `%APPDATA%\KainoTranslator` w bezpiecznym miejscu. Starsze ustawienia mogą zawierać niezaszyfrowane klucze. Wersja 3.0 chroni klucze i listę serwerów proxy za pomocą Windows DPAPI dla bieżącego użytkownika. Starsze wersje nie odczytają chronionych wartości. Nie udostępniaj pliku `settings.json`.

## Kompilacja ze źródeł

Zainstaluj .NET 8 SDK w systemie Windows. Po rozpakowaniu źródeł uruchom `build.bat`. Program znajdziesz w folderze `publish`. Do testowania głównych funkcji służy `test.bat`, a do testowania interfejsu `test-ui.bat`.

---

Instrukcja i lista zmian po rosyjsku · [START_RU.txt](START_RU.txt) · [HTML](KainoTranslator_3.0_Changelog_RU.html) · [Markdown](PATCHNOTES.md)
