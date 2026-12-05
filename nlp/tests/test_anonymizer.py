import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from app.services.anonymizer_service import AnonymizerService
from app.services.regex_cleaner import RegexCleaner


def test_building_regex_does_not_corrupt_ordinary_words():
    text = "Работа из дома, домашний интернет, доменная область, ул. Ленина, д. 10, кв. 5"
    cleaned = RegexCleaner.BUILDING_REGEX.sub("[АДРЕС]", text)

    assert "дома" in cleaned
    assert "домашний" in cleaned
    assert "доменная" in cleaned
    assert "д. 10, кв. 5" not in cleaned


def test_inn_context_regex_ignores_plain_ten_digit_ids():
    text = "ID резюме: 1234567890, ИНН 7707083893"
    matches = [m.group(1) for m in RegexCleaner.INN_CONTEXT_REGEX.finditer(text)]

    assert matches == ["7707083893"]


def test_anonymizer_extracts_name_contacts_and_ignores_city_header():
    service = AnonymizerService()

    res_name = service.process("Иванов Иван Иванович\nEmail: ivanov@example.com\nТел: +7 (999) 123-45-67")
    assert res_name.entities.last_name == "Иванов"
    assert res_name.entities.first_name == "Иван"
    assert res_name.entities.patronymic == "Иванович"
    assert "[ФИО]" in res_name.anonymized_text
    assert "[EMAIL]" in res_name.anonymized_text
    assert "[ТЕЛЕФОН]" in res_name.anonymized_text

    res_city = service.process("Москва, удалённо\nBackend разработчик")
    assert res_city.entities.full_name is None
