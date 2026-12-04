pipeline {
    agent any

    environment {
        DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        DOTNET_NOLOGO = '1'
        CONFIGURATION = 'Release'
        IMAGE_NAME = 'phonestore-api'
        IMAGE_TAG = "${env.BUILD_NUMBER}"
    }

    options {
        buildDiscarder(logRotator(numToKeepStr: '10'))
        timestamps()
        timeout(time: 30, unit: 'MINUTES')
    }

    stages {
        stage('Checkout') {
            steps {
                echo '=== [N2LHTBLTT-37] Checking out repository ==='
                checkout scm
            }
        }

        stage('Restore Dependencies') {
            steps {
                echo '=== Restoring .NET NuGet packages ==='
                bat 'dotnet restore PhoneStore.slnx'
            }
        }

        stage('Build Solution') {
            steps {
                echo '=== Building PhoneStore Solution (Release) ==='
                bat "dotnet build PhoneStore.slnx --configuration ${CONFIGURATION} --no-restore"
            }
        }

        stage('Run Unit, Architecture & Integration Tests') {
            steps {
                echo '=== Running Unit, Architecture and Integration Tests ==='
                bat "dotnet test tests/PhoneStore.UnitTests/PhoneStore.UnitTests.csproj --configuration ${CONFIGURATION} --no-build --logger trx;LogFileName=unit-tests.trx"
                bat "dotnet test tests/PhoneStore.ArchitectureTests/PhoneStore.ArchitectureTests.csproj --configuration ${CONFIGURATION} --no-build --logger trx;LogFileName=arch-tests.trx"
                bat "dotnet test tests/PhoneStore.IntegrationTests/PhoneStore.IntegrationTests.csproj --configuration ${CONFIGURATION} --no-build --logger trx;LogFileName=integration-tests.trx"
            }
        }

        stage('Docker Build') {
            steps {
                echo '=== Building Multi-stage Docker Image ==='
                bat "docker build -f docker/Dockerfile.api -t ${IMAGE_NAME}:${IMAGE_TAG} ."
            }
        }

        stage('Deploy Staging & Health Check') {
            steps {
                echo '=== Deploying via Docker Compose with tag ${IMAGE_TAG} ==='
                bat """
                    set IMAGE_TAG=${IMAGE_TAG}
                    docker compose -f docker/docker-compose.prod.yml --env-file docker/env.prod up -d --no-build
                    powershell -Command "Start-Sleep -Seconds 10; try { \$r = Invoke-WebRequest -Uri 'http://localhost/health/ready' -UseBasicParsing -TimeoutSec 10; if (\$r.StatusCode -ne 200) { exit 1 } } catch { exit 1 }"
                """
            }
        }
    }

    post {
        always {
            echo '=== Archiving Test Results ==='
            junit allowEmptyResults: true, testResults: '**/TestResults/*.trx'
            cleanWs()
        }
        success {
            echo "Pipeline completed successfully for build #${env.BUILD_NUMBER}!"
        }
        failure {
            echo "Pipeline failed on build #${env.BUILD_NUMBER}. Please check logs."
        }
    }
}
