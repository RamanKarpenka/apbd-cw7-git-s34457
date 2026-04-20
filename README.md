# apbd-cw7-git-s34457
Project Domowy 7

# ClinicApi

REST API dla przychodni medycznej zbudowane w ASP.NET Core z ADO.NET.

## Co zrobiłem

Zaimplementowałem backend do obsługi wizyt pacjentów bez użycia Entity Framework.
Cała komunikacja z bazą danych odbywa się ręcznie przez SqlConnection, SqlCommand i SqlDataReader.

Aplikacja obsługuje pięć endpointów dla zasobu Appointment:
- pobieranie listy wizyt z opcjonalnym filtrowaniem po statusie i nazwisku pacjenta
- pobieranie szczegółów pojedynczej wizyty
- dodawanie nowej wizyty z walidacją reguł biznesowych
- aktualizację istniejącej wizyty
- usuwanie wizyty

## Czego się nauczyłem

Przy pracy nad tym zadaniem przećwiczyłem łączenie aplikacji ASP.NET Core z SQL Server przez ADO.NET,
ręczne mapowanie wyników SqlDataReader na DTO oraz parametryzację zapytań jako ochronę przed SQL Injection.
Nauczyłem się też jak poprawnie obsługiwać statusy HTTP w zależności od wyniku operacji
oraz jak implementować proste reguły biznesowe po stronie aplikacji.

## Technologie

- ASP.NET Core Web API
- ADO.NET (Microsoft.Data.SqlClient)
- SQL Server
