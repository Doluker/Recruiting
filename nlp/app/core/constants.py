# Белый список терминов, которые NER-модель ошибочно считает организациями/локациями/ФИО
TECH_WHITELIST = {
    # Языки программирования
    "python", "go", "golang", "java", "c#", "c++", "c", "rust", "kotlin", "swift",
    "typescript", "javascript", "js", "ts", "php", "ruby", "scala", "dart", "sql", "bash", "shell", "html", "css",

    # Фреймворки и библиотеки
    "fastapi", "django", "flask", "aiohttp", "sqlalchemy", "celery", "pydantic", "spring", "asp.net",
    "react", "vue", "angular", "node.js", "express", "next.js", "nestjs", "pytest", "nunit", "junit",

    # Базы данных, кэши, брокеры
    "postgresql", "postgres", "mysql", "mongodb", "redis", "clickhouse", "kafka", "apache kafka",
    "rabbitmq", "elasticsearch", "cassandra", "oracle", "sqlite",

    # DevOps, инфраструктура, облака
    "docker", "kubernetes", "k8s", "gitlab", "gitlab ci", "github", "git", "ci/cd", "prometheus",
    "grafana", "terraform", "ansible", "aws", "azure", "gcp", "linux",

    # Иностранные языки
    "английский", "русский", "немецкий", "французский", "испанский", "итальянский", "китайский",

    # Глаголы и заголовки резюме
    "увлекаюсь", "интегрировал", "разработал", "руководство", "спроектировал", "оптимизировал",
    "настроил", "участвовал", "поддержка", "развитие", "опыт", "навыки", "стек", "образование",
    "специальность", "факультет", "диплом", "сертификат", "обо мне", "о себе", "информатика"
}