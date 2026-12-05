@echo off
setlocal
cd /d "%~dp0"

echo Select Docker restart mode:
echo   1 - Keep DB and S3 data (docker compose down)
echo   2 - Full wipe with volumes (docker compose down -v)
set /p RESET_MODE="Enter 1 or 2 [default 1]: "

if "%RESET_MODE%"=="2" (
    set "DOWN_CMD=docker compose down -v"
    set "DOWN_LABEL=Full wipe of containers and volumes"
) else (
    set "DOWN_CMD=docker compose down"
    set "DOWN_LABEL=Stopping containers (keeping data)"
)

echo.
echo [1/4] %DOWN_LABEL%...
call %DOWN_CMD%
if errorlevel 1 (
    echo.
    echo ERROR: failed to stop containers.
    exit /b 1
)

echo.
echo [2/4] Running .NET tests...
call dotnet test Recruiting.Tests\Recruiting.Tests.csproj
if errorlevel 1 (
    echo.
    echo ERROR: .NET tests failed! Docker deploy aborted.
    exit /b 1
)

echo.
echo [3/4] Running Python tests (nlp)...
if exist nlp\.venv\Scripts\python.exe (
    nlp\.venv\Scripts\python.exe -m pytest nlp\tests\test_anonymizer.py -v
    if errorlevel 1 (
        echo.
        echo ERROR: Python tests failed! Docker deploy aborted.
        exit /b 1
    )
) else (
    echo Skipping pytest: nlp\.venv not found.
)

echo.
echo [4/4] Building and starting all containers...
call docker compose up -d --build
if errorlevel 1 (
    echo.
    echo ERROR: failed to start containers.
    exit /b 1
)

echo.
echo Done! Services are running:
echo   Web UI / API : http://localhost:5000
echo   NLP Swagger  : http://localhost:8000/docs
echo   RabbitMQ UI  : http://localhost:15672
